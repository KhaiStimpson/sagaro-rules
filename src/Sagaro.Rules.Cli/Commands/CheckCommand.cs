using System.Collections.Immutable;
using System.CommandLine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Cli.Baselines;
using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Baselines;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules check</c>: the rules' findings for the solution, some files, or what changed since a ref, the way
/// the analyzer reports them (repo and user store rules, baselined findings left out). What Claude's pre-PR hook runs.
/// </summary>
internal static class CheckCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string?> path = CommandSupport.PathArgument();
        Option<string[]> files = new("--files") { Description = "Only these files (every line).", AllowMultipleArgumentsPerToken = true };
        Option<string?> changedSince = new("--changed-since") { Description = "Only lines added or changed since this ref's merge base with HEAD (working tree and untracked files included), e.g. origin/main." };
        Option<bool> wholeFiles = new("--whole-files") { Description = "With --changed-since: every finding in a changed file, not only on changed lines." };
        Option<string> failOn = new("--fail-on") { Description = "Exit 1 when there's a finding at this severity or above: error (the default, like dotnet build), warning, info, any, or none.", DefaultValueFactory = _ => "error" };
        failOn.AcceptOnlyFromAmong("error", "warning", "info", "any", "none");
        Option<string> format = CommandSupport.FormatOption("text", "json");
        Command command = new("check", "Report rule violations (repo and user store rules) in the solution, some files, or the changes since a ref.");
        command.Arguments.Add(path);
        command.Options.Add(files);
        command.Options.Add(changedSince);
        command.Options.Add(wholeFiles);
        command.Options.Add(failOn);
        command.Options.Add(format);
        command.SetAction((parse, cancellationToken) => RunAsync(
            env,
            new Request(parse.GetValue(path), parse.GetValue(files) ?? [], parse.GetValue(changedSince), parse.GetValue(wholeFiles), parse.GetValue(failOn)!, parse.GetValue(format)!),
            cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliEnvironment env, Request request, CancellationToken cancellationToken)
    {
        if (request.Files.Length > 0 && request.ChangedSince is not null)
        {
            await env.Error.WriteLineAsync("Use --files or --changed-since, not both.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        ChangedLines? changes = null;
        if (request.ChangedSince is { } reference)
        {
            (changes, string? error) = await ChangedLines.SinceAsync(env.CurrentDirectory, reference, cancellationToken).ConfigureAwait(false);
            if (changes is null)
            {
                await env.Error.WriteLineAsync(error).ConfigureAwait(false);
                return ExitCodes.UsageError;
            }
        }
        else if (request.Files.Length > 0)
        {
            changes = ChangedLines.WholeFiles(request.Files.Select(f => Path.GetFullPath(f, env.CurrentDirectory)));
        }

        (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env, request.Path, cancellationToken).ConfigureAwait(false);
        if (workspace is null)
        {
            return exitCode;
        }

        using (workspace)
        {
            CheckReport report = await CheckAsync(workspace, workspace.Solution, changes, request.WholeFiles || request.Files.Length > 0, cancellationToken).ConfigureAwait(false);
            int failing = report.Findings.Count(f => Fails(f.Severity, request.FailOn));
            if (request.Format == "json")
            {
                CliJson.Write(env.Output, new
                {
                    succeeded = failing == 0,
                    failOn = request.FailOn,
                    scope = changes is null ? "solution" : request.ChangedSince is null ? "files" : "changedSince",
                    changedSince = request.ChangedSince,
                    files = report.FilesChecked,
                    baselined = report.Baselined,
                    findings = report.Findings.Select(f => new
                    {
                        file = RepoPath.Relative(workspace.Root, f.Path),
                        path = f.Path,
                        line = f.Line,
                        column = f.Column,
                        severity = f.Severity,
                        ruleId = f.RuleId,
                        message = f.Message,
                        layer = RuleLayers.ToName(f.Layer),
                        ruleFile = f.RuleFile,
                        fix = f.Replacement,
                    }),
                    warnings = report.Warnings,
                });
                return failing > 0 ? ExitCodes.Failed : ExitCodes.Ok;
            }

            foreach (string warning in report.Warnings)
            {
                await env.Error.WriteLineAsync("Warning: " + warning).ConfigureAwait(false);
            }

            await env.Output.WriteLineAsync(Headline(report, changes is not null, request.ChangedSince)).ConfigureAwait(false);
            if (report.Findings.Count > 0)
            {
                await env.Output.WriteLineAsync().ConfigureAwait(false);
            }

            foreach (CheckFinding f in report.Findings)
            {
                ConsoleColor color = f.Severity switch { "error" => ConsoleColor.Red, "warning" => ConsoleColor.Yellow, _ => ConsoleColor.Gray };
                string from = RuleLayers.IsStore(f.Layer) ? " [user store]" : "";
                await env.Output.WriteLineAsync($"{RepoPath.Relative(workspace.Root, f.Path)}({f.Line},{f.Column}): {env.Paint(f.Severity, color)} {f.RuleId}: {f.Message}{from}").ConfigureAwait(false);
            }

            return failing > 0 ? ExitCodes.Failed : ExitCodes.Ok;
        }
    }

    /// <summary>The findings in <paramref name="solution"/> (only changed lines or files when <paramref name="changes"/> is given), baselines applied.</summary>
    public static async Task<CheckReport> CheckAsync(LoadedWorkspace workspace, Solution solution, ChangedLines? changes, bool wholeFiles, CancellationToken cancellationToken)
    {
        BaselineSet baselines = BaselineService.Load(workspace);
        List<CheckFinding> findings = [];
        HashSet<string> warnings = new(StringComparer.Ordinal);
        int baselined = 0;
        int files = 0;
        IReadOnlyList<Project> projects = workspace.ProjectsIn(solution);
        foreach (Project project in projects)
        {
            foreach (RuleShadowing shadowing in workspace.Rules.Load(project).Shadowed.Where(s => s.Kind == RuleShadowKind.SameId))
            {
                warnings.Add($"{shadowing.By.Id} in {RepoPath.Relative(workspace.Root, shadowing.By.Path)} shadows your store rule {shadowing.Shadowed.FileName}, so the store rule never runs in this repo. Give one of them another id.");
            }
        }

        await foreach (DocumentFindings scanned in SolutionScan.RunAsync(projects, workspace.Rules.For, cancellationToken, include: changes is null ? null : changes.Contains).ConfigureAwait(false))
        {
            files++;
            ImmutableHashSet<RuleFinding> hidden = baselines.Baselined(scanned.Findings, scanned.Document.FilePath);
            foreach (RuleFinding finding in scanned.Findings)
            {
                if (hidden.Contains(finding))
                {
                    baselined++;
                    continue;
                }

                LinePosition start = finding.Location.GetLineSpan().StartLinePosition;
                string path = scanned.Document.FilePath!;
                if (changes is not null && !wholeFiles && !changes.Contains(path, start.Line + 1))
                {
                    continue;
                }

                findings.Add(new CheckFinding(path, start.Line + 1, start.Character + 1, Severity(finding.Rule), finding.Rule.Id, finding.DisplayMessage, finding.Rule.Layer, finding.Rule.Path, finding.Replacement));
            }
        }

        return new CheckReport([.. findings.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Line).ThenBy(f => f.Column)], files, baselined, [.. warnings.Order(StringComparer.Ordinal)]);
    }

    public static bool Fails(string severity, string failOn) => failOn switch
    {
        "none" => false,
        "any" or "info" => true,
        "warning" => severity is "error" or "warning",
        _ => severity == "error",
    };

    private static string Severity(Rule rule) => rule.DiagnosticSeverity switch
    {
        DiagnosticSeverity.Error => "error",
        DiagnosticSeverity.Info => "info",
        DiagnosticSeverity.Hidden => "hidden",
        _ => "warning",
    };

    private static string Headline(CheckReport report, bool limited, string? changedSince)
    {
        string where = changedSince is not null ? $"in the changes since {changedSince}" : limited ? "in the files given" : "in the solution";
        string count = report.Findings.Count switch
        {
            0 => $"No rule violations {where}.",
            1 => $"1 rule violation {where}.",
            _ => $"{report.Findings.Count} rule violations {where}.",
        };
        int errors = report.Findings.Count(f => f.Severity == "error");
        if (errors > 0)
        {
            count += errors == 1 ? " 1 is an error." : $" {errors} are errors.";
        }

        return report.Baselined > 0 ? count + $" ({report.Baselined} baselined, not shown.)" : count;
    }

    private sealed record Request(string? Path, string[] Files, string? ChangedSince, bool WholeFiles, string FailOn, string Format);
}

internal sealed record CheckFinding(string Path, int Line, int Column, string Severity, string RuleId, string Message, RuleLayer Layer, string RuleFile, string? Replacement);

internal sealed record CheckReport(IReadOnlyList<CheckFinding> Findings, int FilesChecked, int Baselined, IReadOnlyList<string> Warnings);
