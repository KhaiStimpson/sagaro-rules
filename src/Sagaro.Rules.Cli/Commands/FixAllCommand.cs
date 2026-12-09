using System.CommandLine;
using Sagaro.Rules.Cli.Fixing;
using Sagaro.Rules.Cli.Workspace;

namespace Sagaro.Rules.Cli.Commands;

/// <summary><c>sagaro-rules fix-all</c>: applies every replace rule's fix across the solution (or prints the diff).</summary>
internal static class FixAllCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string?> path = CommandSupport.PathArgument();
        Option<string?> rule = new("--rule") { Description = "Only this rule's fixes, e.g. SR0001." };
        Option<bool> dryRun = new("--dry-run") { Description = "Print a unified diff instead of changing files." };
        Option<string> format = CommandSupport.FormatOption("text", "json");
        Command command = new("fix-all", "Apply every replace rule's fix across the solution.");
        command.Arguments.Add(path);
        command.Options.Add(rule);
        command.Options.Add(dryRun);
        command.Options.Add(format);
        command.SetAction((parse, cancellationToken) => RunAsync(env, parse.GetValue(path), parse.GetValue(rule), parse.GetValue(dryRun), parse.GetValue(format)!, cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliEnvironment env, string? path, string? ruleId, bool dryRun, string format, CancellationToken cancellationToken)
    {
        (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env, path, cancellationToken).ConfigureAwait(false);
        if (workspace is null)
        {
            return exitCode;
        }

        using (workspace)
        {
            IReadOnlyList<FileFix> fixes = await SolutionFixer.FixAsync(workspace, ruleId, cancellationToken).ConfigureAwait(false);
            if (!dryRun)
            {
                SolutionFixer.Write(fixes);
            }

            if (format == "json")
            {
                CliJson.Write(env.Output, new
                {
                    dryRun,
                    fixes = fixes.Sum(f => f.Total),
                    files = fixes.Select(f => new { path = RepoPath.Relative(workspace.Root, f.Path), byRule = f.FixedByRule, diff = dryRun ? UnifiedDiff.Create(RepoPath.Relative(workspace.Root, f.Path), f.OldText.ToString(), f.NewText.ToString()) : null }),
                });
                return ExitCodes.Ok;
            }

            await env.Output.WriteLineAsync(Headline(fixes, ruleId, dryRun)).ConfigureAwait(false);
            if (fixes.Count == 0)
            {
                return ExitCodes.Ok;
            }

            await env.Output.WriteLineAsync().ConfigureAwait(false);
            foreach (IGrouping<string, KeyValuePair<string, int>> byRule in fixes.SelectMany(f => f.FixedByRule).GroupBy(kv => kv.Key, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                await env.Output.WriteLineAsync($"  {byRule.Key}: {Plural(byRule.Sum(kv => kv.Value), "fix", "fixes")}").ConfigureAwait(false);
            }

            await env.Output.WriteLineAsync().ConfigureAwait(false);
            foreach (FileFix fix in fixes)
            {
                string relative = RepoPath.Relative(workspace.Root, fix.Path);
                if (dryRun)
                {
                    await env.Output.WriteAsync(UnifiedDiff.Create(relative, fix.OldText.ToString(), fix.NewText.ToString())).ConfigureAwait(false);
                }
                else
                {
                    string rules = string.Join(", ", fix.FixedByRule.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key} x{kv.Value}"));
                    await env.Output.WriteLineAsync($"  {relative}  ({rules})").ConfigureAwait(false);
                }
            }

            return ExitCodes.Ok;
        }
    }

    private static string Headline(IReadOnlyList<FileFix> fixes, string? ruleId, bool dryRun)
    {
        string scope = ruleId is null ? "" : " for " + ruleId.ToUpperInvariant();
        if (fixes.Count == 0)
        {
            return $"Nothing to fix{scope}.";
        }

        string what = $"{Plural(fixes.Sum(f => f.Total), "fix", "fixes")} in {Plural(fixes.Count, "file", "files")}{scope}";
        return dryRun ? $"Would make {what} (dry run: nothing was changed)." : $"Made {what}.";
    }

    private static string Plural(int count, string one, string many) => count == 1 ? $"1 {one}" : $"{count} {many}";
}
