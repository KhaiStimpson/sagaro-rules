using System.CommandLine;
using System.Globalization;
using Sagaro.Rules.Cli.Testing;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Commands;

/// <summary><c>sagaro-rules test</c>: every rule's examples, and every rule file's problems. What CI runs.</summary>
internal static class TestCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string?> path = CommandSupport.PathArgument();
        Option<string> format = CommandSupport.FormatOption("text", "json");
        Command command = new("test", "Run every rule's examples (bad -> one finding, good -> none, fix(bad) == good) and check every rule file.");
        command.Arguments.Add(path);
        command.Options.Add(format);
        command.SetAction((parse, cancellationToken) => RunAsync(env, parse.GetValue(path), parse.GetValue(format)!, cancellationToken));
        return command;
    }

    public static async Task<int> RunAsync(CliEnvironment env, string? path, string format, CancellationToken cancellationToken)
    {
        (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env, path, cancellationToken);
        if (workspace is null)
        {
            return exitCode;
        }

        using (workspace)
        {
            RuleTestReport report = await RuleTestRunner.RunAsync(workspace.Projects, workspace.Rules, cancellationToken);
            if (format == "json")
            {
                WriteJson(env, report, workspace.Root);
            }
            else
            {
                WriteText(env, report, workspace.Root);
            }

            return report.Succeeded ? ExitCodes.Ok : ExitCodes.Failed;
        }
    }

    private static void WriteText(CliEnvironment env, RuleTestReport report, string root)
    {
        TextWriter o = env.Output;
        o.WriteLine(Headline(report));
        if (report.Rules.Count > 0)
        {
            o.WriteLine();
        }

        foreach (RuleTestOutcome outcome in report.Rules)
        {
            // PASS is plain text: passing states are never coloured.
            string label = outcome.Status switch
            {
                RuleTestStatus.Passed => "PASS",
                RuleTestStatus.Failed => env.Paint("FAIL", ConsoleColor.Red),
                _ => env.Paint("SKIP", ConsoleColor.Gray),
            };
            o.WriteLine($"{label}  {outcome.Rule.Id}  {outcome.Rule.Title}  ({RepoPath.Relative(root, outcome.Rule.Path)})");
            foreach (string reason in outcome.Reasons)
            {
                o.WriteLine("      " + reason.Replace("\n", "\n      ", StringComparison.Ordinal));
            }
        }

        if (report.InstalledPacks.Count > 0)
        {
            o.WriteLine();
            o.WriteLine($"Not run: the examples of {string.Join(", ", report.InstalledPacks)} (a rule pack's examples run in the pack's own project).");
        }

        if (report.Problems.Count > 0)
        {
            o.WriteLine();
            int files = report.Problems.Select(p => p.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            o.WriteLine(files == 1 ? "1 rule file has problems:" : $"{files} rule files have problems:");
            foreach (RuleLoadError problem in report.Problems)
            {
                string severity = problem.IsWarning ? env.Paint("warning", ConsoleColor.Yellow) : env.Paint("error", ConsoleColor.Red);
                o.WriteLine($"  {RepoPath.Relative(root, problem.Path)}({problem.Line}): {severity}: {problem.Message}");
            }
        }
    }

    private static string Headline(RuleTestReport report)
    {
        int total = report.Rules.Count;
        string examples = total switch
        {
            0 => "No rules found.",
            _ when report.Failed > 0 => string.Format(CultureInfo.InvariantCulture, "{0} of {1} {2} failed {3} examples.", report.Failed, total, total == 1 ? "rule" : "rules", report.Failed == 1 ? "its" : "their"),
            _ when report.Passed == total => total == 1 ? "The rule passes its examples." : $"All {total} rules pass their examples.",
            _ => $"{report.Passed} of {total} rules pass their examples; {report.Skipped} {(report.Skipped == 1 ? "has" : "have")} none to run.",
        };
        return report.Errors switch
        {
            0 => examples,
            1 => examples + " 1 rule file problem stops a rule from running.",
            _ => examples + $" {report.Errors} rule file problems stop rules from running.",
        };
    }

    private static void WriteJson(CliEnvironment env, RuleTestReport report, string root) => CliJson.Write(env.Output, new
    {
        succeeded = report.Succeeded,
        passed = report.Passed,
        failed = report.Failed,
        skipped = report.Skipped,
        rules = report.Rules.Select(r => new
        {
            id = r.Rule.Id,
            title = r.Rule.Title,
            file = RepoPath.Relative(root, r.Rule.Path),
            status = r.Status,
            reasons = r.Reasons,
            project = r.Project,
        }),
        problems = report.Problems.Select(p => new
        {
            file = RepoPath.Relative(root, p.Path),
            line = p.Line,
            severity = p.IsWarning ? "warning" : "error",
            message = p.Message,
        }),
    });
}
