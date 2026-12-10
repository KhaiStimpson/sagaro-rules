using System.CommandLine;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Baselines;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Baselines;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules baseline &lt;id&gt;|--all [--update]</c> and <c>baseline status</c>: record today's violations so they are
/// reported as hidden, then burn them down. A baseline only ever shrinks.
/// </summary>
internal static class BaselineCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string[]> targets = new("id-or-path")
        {
            Description = "The rule id to baseline (e.g. SR0001) and, optionally, the solution or project (default: the current folder).",
            Arity = new ArgumentArity(0, 2),
        };
        Option<bool> all = new("--all") { Description = "Every rule that has violations." };
        Option<bool> update = new("--update") { Description = "Shrink the existing baseline to the violations that remain (never adds new ones)." };
        Option<bool> force = new("--force") { Description = "Re-record an existing baseline from scratch (adds today's violations)." };
        Option<bool> store = new("--store") { Description = "Keep the baseline in your user store (~/.sagaro/repos/<key>/baseline/) instead of the repo. Store rules' baselines always go there." };
        Command command = new("baseline", "Record a rule's current violations in .sagaro/baseline/<id>.json: they're reported as hidden, new ones at full severity.");
        command.Arguments.Add(targets);
        command.Options.Add(all);
        command.Options.Add(update);
        command.Options.Add(force);
        command.Options.Add(store);
        command.SetAction((parse, cancellationToken) =>
        {
            string[] values = parse.GetValue(targets) ?? [];
            string? id = values.FirstOrDefault(RuleIds.IsInPool);
            string? path = values.FirstOrDefault(v => !RuleIds.IsInPool(v));
            return RunAsync(env, path, id, new Mode(parse.GetValue(all), parse.GetValue(update), parse.GetValue(force), parse.GetValue(store)), cancellationToken);
        });

        Argument<string?> statusPath = CommandSupport.PathArgument();
        Command status = new("status", "Burn-down for every baseline: how many are left, fixed, and new.");
        status.Arguments.Add(statusPath);
        status.SetAction((parse, cancellationToken) => StatusAsync(env, parse.GetValue(statusPath), cancellationToken));
        command.Subcommands.Add(status);
        return command;
    }

    private static async Task<int> RunAsync(CliEnvironment env, string? path, string? id, Mode mode, CancellationToken cancellationToken)
    {
        if ((id is null) == !mode.All || (mode.Update && mode.Force))
        {
            await env.Error.WriteLineAsync("Give one rule id (sagaro-rules baseline SR0001) or --all; and --update or --force, not both.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env, path, cancellationToken).ConfigureAwait(false);
        if (workspace is null)
        {
            return exitCode;
        }

        using (workspace)
        {
            if (mode.Store && workspace.Rules.Store is null)
            {
                await env.Error.WriteLineAsync("--store needs the user rule store, and it is switched off (--no-store, SAGARO_NO_STORE or store.enabled: false).").ConfigureAwait(false);
                return ExitCodes.UsageError;
            }

            // Store baselines live under the repo's key: never write them under a guess (git didn't answer in time).
            if (workspace.Rules.KnownRepo() is { KeyKnown: false })
            {
                await env.Error.WriteLineAsync(RepoIdentity.UnknownKeyMessage).ConfigureAwait(false);
                return ExitCodes.Failed;
            }

            IReadOnlyDictionary<string, RuleViolations> violations = await BaselineService.CollectAsync(workspace, workspace.Solution, r => BaselineService.TargetFor(workspace, r, mode.Store).Root, cancellationToken).ConfigureAwait(false);
            List<string> ids;
            if (id is not null)
            {
                if (!violations.ContainsKey(id))
                {
                    await env.Error.WriteLineAsync($"No project runs a rule {RuleIds.Normalize(id)}. Run sagaro-rules test to list the rules.").ConfigureAwait(false);
                    return ExitCodes.UsageError;
                }

                ids = [RuleIds.Normalize(id)];
            }
            else
            {
                ids = [.. violations.Values.Where(v => v.Entries.Count > 0 || BaselineService.Read(BaselineService.TargetFor(workspace, v.Rule, mode.Store), v.Rule.Id).Baseline is not null).Select(v => v.Rule.Id).Order(StringComparer.Ordinal)];
                if (ids.Count == 0)
                {
                    await env.Output.WriteLineAsync("No rule has violations: nothing to baseline.").ConfigureAwait(false);
                    return ExitCodes.Ok;
                }
            }

            int result = ExitCodes.Ok;
            foreach (string ruleId in ids)
            {
                result = Math.Max(result, await BaselineOneAsync(env, workspace.Root, BaselineService.TargetFor(workspace, violations[ruleId].Rule, mode.Store), violations[ruleId], mode, single: id is not null).ConfigureAwait(false));
            }

            return result;
        }
    }

    private static async Task<int> BaselineOneAsync(CliEnvironment env, string root, BaselineTarget target, RuleViolations violations, Mode mode, bool single)
    {
        string ruleId = violations.Rule.Id;
        (Baseline? existing, string? error) = BaselineService.Read(target, ruleId);
        if (error is not null && !mode.Force)
        {
            await env.Error.WriteLineAsync($"{ruleId}: the baseline can't be read ({error}). Fix it, or re-record it with --force.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        if (existing is not null && !mode.Force)
        {
            if (!mode.Update)
            {
                if (single)
                {
                    await env.Error.WriteLineAsync($"{ruleId} already has a baseline ({existing.Entries.Count} violations). Use --update to shrink it, or --force to re-record it.").ConfigureAwait(false);
                    return ExitCodes.UsageError;
                }

                await env.Output.WriteLineAsync($"{ruleId}: already baselined; skipped (use --update to shrink it).").ConfigureAwait(false);
                return ExitCodes.Ok;
            }

            BaselineUpdate update = BaselineUpdate.Compare(existing, violations.Entries);
            BaselineService.Write(target, update.Shrunk);
            await env.Output.WriteLineAsync(update.Summary).ConfigureAwait(false);
            return ExitCodes.Ok;
        }

        if (mode.Update)
        {
            await env.Error.WriteLineAsync($"{ruleId} has no baseline to update. Record one with: sagaro-rules baseline {ruleId}").ConfigureAwait(false);
            return single ? ExitCodes.UsageError : ExitCodes.Ok;
        }

        Baseline baseline = new(ruleId, violations.Entries);
        string file = BaselineService.Write(target, baseline);
        int files = baseline.Entries.Select(e => e.File).Distinct(StringComparer.Ordinal).Count();
        string what = baseline.Entries.Count == 1 ? "1 violation" : $"{baseline.Entries.Count} violations";
        await env.Output.WriteLineAsync($"{ruleId}: baselined {what} in {files} {(files == 1 ? "file" : "files")} ({(target.InStore ? "user store: " + target.Display : RepoPath.Relative(root, file))}). They're reported as hidden; new ones keep the rule's severity.").ConfigureAwait(false);
        return ExitCodes.Ok;
    }

    private static async Task<int> StatusAsync(CliEnvironment env, string? path, CancellationToken cancellationToken)
    {
        (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env, path, cancellationToken).ConfigureAwait(false);
        if (workspace is null)
        {
            return exitCode;
        }

        using (workspace)
        {
            IReadOnlyList<(string RuleId, BaselineTarget Target)> baselines = BaselineService.AllBaselines(workspace);
            if (baselines.Count == 0)
            {
                await env.Output.WriteLineAsync("No baselines yet. Record one with: sagaro-rules baseline <rule id>").ConfigureAwait(false);
                return ExitCodes.Ok;
            }

            IReadOnlyDictionary<string, RuleViolations> repoRooted = await BaselineService.CollectAsync(workspace, workspace.Solution, _ => workspace.Root, cancellationToken).ConfigureAwait(false);
            IReadOnlyDictionary<string, RuleViolations> storeRooted = workspace.Rules.Repo is { } repo
                ? await BaselineService.CollectAsync(workspace, workspace.Solution, _ => repo.Root, cancellationToken).ConfigureAwait(false)
                : repoRooted;
            int total = 0;
            int left = 0;
            bool newErrors = false;
            List<string> lines = [];
            foreach ((string id, BaselineTarget target) in baselines)
            {
                IReadOnlyDictionary<string, RuleViolations> violations = target.InStore ? storeRooted : repoRooted;
                (Baseline? baseline, string? error) = BaselineService.Read(target, id);
                if (baseline is null)
                {
                    lines.Add($"{id}: the baseline can't be read ({error}).");
                    continue;
                }

                RuleViolations? current = violations.GetValueOrDefault(id);
                BaselineUpdate update = BaselineUpdate.Compare(baseline, current?.Entries ?? []);
                total += baseline.Entries.Count;
                left += update.Shrunk.Entries.Count;
                newErrors |= update.New.Count > 0 && current?.Rule.DiagnosticSeverity == DiagnosticSeverity.Error;
                string where = target.InStore ? " [user store]" : "";
                lines.Add((current is null ? update.Summary + " (no project runs this rule any more.)" : update.Summary) + where);
            }

            int fixedCount = total - left;
            await env.Output.WriteLineAsync($"{left} of {total} baselined violations remain ({fixedCount} fixed) across {baselines.Count} {(baselines.Count == 1 ? "baseline" : "baselines")}.").ConfigureAwait(false);
            await env.Output.WriteLineAsync().ConfigureAwait(false);
            foreach (string line in lines)
            {
                await env.Output.WriteLineAsync("  " + line).ConfigureAwait(false);
            }

            if (fixedCount > 0)
            {
                await env.Output.WriteLineAsync("\nShrink the files with: sagaro-rules baseline --all --update").ConfigureAwait(false);
            }

            return newErrors ? ExitCodes.Failed : ExitCodes.Ok;
        }
    }

    private sealed record Mode(bool All, bool Update, bool Force, bool Store);
}
