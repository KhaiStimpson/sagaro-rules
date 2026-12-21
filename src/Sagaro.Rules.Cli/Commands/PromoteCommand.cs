using System.CommandLine;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Testing;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules promote &lt;id&gt;</c>: moves a store rule into the repo (docs/store.md): a new id from
/// <c>SR0001</c>-<c>SR3999</c>, its examples run against the project, then the store copy removed. With <c>--pr</c>
/// the rule goes in a branch and PR instead (like the PR bot), and the store copy stays until the PR merges.
/// </summary>
internal static class PromoteCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string> id = new("id") { Description = "The store rule to promote, e.g. SR4001." };
        Argument<string?> path = CommandSupport.PathArgument();
        Option<string?> layer = new("--layer") { Description = "repo (every project; the default for global and user repo rules) or project (the default for a user project rule)." };
        layer.AcceptOnlyFromAmong("repo", "project");
        Option<string?> project = new("--project") { Description = "With --layer project: the .csproj (default: the user project rule's own project)." };
        Option<bool> pr = new("--pr") { Description = "Open a branch and PR with the rule (git and gh) instead of writing it into your checkout." };
        Option<string?> baseBranch = new("--base") { Description = "With --pr: the branch to target (default: origin's default branch)." };
        Command command = new("promote", "Move a rule from your user store into the repo (new id SR0001-SR3999, examples checked), or open a PR with it.");
        command.Arguments.Add(id);
        command.Arguments.Add(path);
        command.Options.Add(layer);
        command.Options.Add(project);
        command.Options.Add(pr);
        command.Options.Add(baseBranch);
        command.SetAction((parse, cancellationToken) => RunAsync(
            env,
            new Request(parse.GetValue(id)!, parse.GetValue(path), parse.GetValue(layer), parse.GetValue(project), parse.GetValue(pr), parse.GetValue(baseBranch)),
            cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliEnvironment env, Request request, CancellationToken cancellationToken)
    {
        if (env.Store is null)
        {
            await env.Error.WriteLineAsync("promote moves rules out of the user store, and the store is switched off (--no-store, SAGARO_NO_STORE or store.enabled: false).").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        string start = Path.GetFullPath(request.Path ?? env.CurrentDirectory, env.CurrentDirectory);
        RuleInventory inventory = RuleInventory.Scan(start, env.Store);
        string wanted = RuleIds.Normalize(request.Id);
        // The inventory lists the lowest layer first: the copy that runs is the last one (a user repo rule over a global one).
        InventoryRule? entry = inventory.Rules.LastOrDefault(r => r.Rule.IsFromStore && r.Rule.Id == wanted);
        if (entry is null)
        {
            string ids = string.Join(", ", inventory.Rules.Where(r => r.Rule.IsFromStore).Select(r => r.Rule.Id).Distinct());
            await env.Error.WriteLineAsync($"Your store has no rule {wanted} for this repo{(ids.Length > 0 ? $" (it has {ids})" : "")}. Run sagaro-rules list to see them.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        Rule rule = entry.Rule;
        RuleLayer target = request.Layer is { } named ? CommandSupport.ParseLayer(named) : rule.Layer == RuleLayer.UserProject ? RuleLayer.Project : RuleLayer.Repo;
        string? projectFile = request.Project is { } p ? Path.GetFullPath(p, env.CurrentDirectory)
            : target == RuleLayer.Project ? ProjectFileIn(entry.ProjectDirectory ?? rule.BaseDirectory) : null;
        if (target == RuleLayer.Project && projectFile is null)
        {
            await env.Error.WriteLineAsync($"There's no .csproj in {entry.ProjectDirectory ?? rule.BaseDirectory} for a project rule. Pass --project, or promote it to the repo layer.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        string repoRoot = SagaroRoot.Find(start) ?? inventory.Repo!.Root;
        string folder = target == RuleLayer.Project ? Path.Combine(Path.GetDirectoryName(projectFile!)!, ".sagaro", "rules") : Path.Combine(repoRoot, ".sagaro", "rules");
        string newId = RuleFilePlacement.NextFreeId(inventory.Rules.Select(r => r.Rule.Id).Concat(RuleFilePlacement.FilesOnDisk(folder)), RuleLayer.Repo);
        Rule promoted = RuleParser.Parse(rule.Path, File.ReadAllText(rule.Path)).Rule!;
        promoted.Id = newId;
        string content = RuleFileWriter.Render(promoted, $"# Promoted from the user store ({wanted}, {RuleLayers.ToLabel(rule.Layer)})");
        string newPath = Path.Combine(folder, RuleFilePlacement.FileName(newId, promoted.Title.Length > 0 ? promoted.Title : newId));

        // The examples run as the repo rule they're about to become, against the project they'll apply to.
        (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env, request.Path, cancellationToken).ConfigureAwait(false);
        if (workspace is null)
        {
            return exitCode;
        }

        using (workspace)
        {
            Rule candidate = RuleParser.Parse(newPath, content).Rule!;
            IReadOnlyList<Project> projects = workspace.Projects;
            Project? runOn = projects.FirstOrDefault(x => projectFile is not null && string.Equals(x.FilePath, projectFile, StringComparison.OrdinalIgnoreCase))
                ?? projects.FirstOrDefault(x => CompiledScope.Create(candidate).AppliesToProject(x.AssemblyName))
                ?? (projects.Count > 0 ? projects[0] : null);
            if (runOn is null)
            {
                await env.Error.WriteLineAsync("There's no C# project to run the rule's examples against.").ConfigureAwait(false);
                return ExitCodes.UsageError;
            }

            RuleTestOutcome outcome = await RuleTestRunner.RunRuleAsync(candidate, runOn, cancellationToken).ConfigureAwait(false);
            if (outcome.Status == RuleTestStatus.Failed)
            {
                await env.Output.WriteLineAsync($"{wanted} wasn't promoted: its examples fail against {runOn.Name}. Nothing changed.").ConfigureAwait(false);
                foreach (string reason in outcome.Reasons)
                {
                    await env.Output.WriteLineAsync("  " + reason).ConfigureAwait(false);
                }

                return ExitCodes.Failed;
            }

            string examples = outcome.Status == RuleTestStatus.Passed ? $"Its examples pass against {runOn.Name}." : "It has no examples to run; add some (bad and good) so CI tests it.";
            string relative = Path.GetRelativePath(inventory.Repo!.Root, newPath).Replace('\\', '/');
            if (request.Pr)
            {
                string title = $"feat(rules): add {newId} {promoted.Title}".TrimEnd();
                string body = PullRequestBody(promoted, newId, wanted, rule.Layer, outcome, runOn.Name);
                string branch = "sagaro-rules/" + Path.GetFileNameWithoutExtension(newPath);
                (string? url, string? error) = await env.PullRequests.OpenAsync(new RulePullRequest(inventory.Repo.Root, relative, content, branch, title, body, request.BaseBranch), cancellationToken).ConfigureAwait(false);
                if (url is null)
                {
                    await env.Error.WriteLineAsync(error).ConfigureAwait(false);
                    return ExitCodes.Failed;
                }

                await env.Output.WriteLineAsync($"Opened {url}: {newId} ({relative}) on {branch}. {examples}").ConfigureAwait(false);
                await env.Output.WriteLineAsync($"Your store keeps {wanted} until the PR merges; after that it's the same rule as {newId} and is skipped.").ConfigureAwait(false);
                return ExitCodes.Ok;
            }

            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(newPath, content, cancellationToken).ConfigureAwait(false);

            // A global rule belongs to every repo the store knows: it stays, and here it's now the same rule as the
            // promoted one, so it's skipped. Only this repo's own store copy (user repo or user project) moves.
            bool keptGlobal = rule.Layer == RuleLayer.Global;
            if (!keptGlobal)
            {
                File.Delete(rule.Path);
            }

            string storeBaseline = env.Store.Layout.BaselineFile(inventory.Repo.Key, wanted);
            bool hadBaseline = File.Exists(storeBaseline);
            if (hadBaseline)
            {
                File.Delete(storeBaseline);
            }

            env.Store.Remember(inventory.Repo);
            string fromStore = keptGlobal
                ? $"{wanted} stays in your store's global layer for your other repos; here it's the same rule as {newId} and is skipped."
                : "removed it from your store.";
            await env.Output.WriteLineAsync($"Promoted {wanted} to {newId} in {RepoPath.Relative(inventory.Repo.Root, newPath)} ({RuleLayers.ToLabel(target)} layer){(keptGlobal ? "." : " and")} {fromStore} {examples}").ConfigureAwait(false);
            if (hadBaseline)
            {
                await env.Output.WriteLineAsync($"Its store baseline was removed (fingerprints include the rule id). Record one for the repo with: sagaro-rules baseline {newId}").ConfigureAwait(false);
            }

            await env.Output.WriteLineAsync("Commit it and open a PR: rules are reviewed like code.").ConfigureAwait(false);
            return ExitCodes.Ok;
        }
    }

    private static string? ProjectFileIn(string directory)
    {
        string folder = directory.Replace('/', Path.DirectorySeparatorChar);
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.csproj").Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault() : null;
    }

    private static string PullRequestBody(Rule rule, string newId, string storeId, RuleLayer from, RuleTestOutcome outcome, string project)
    {
        string what = rule.Kind switch
        {
            RuleKind.Require => $"every `{rule.Require!.On}` without one of {string.Join(", ", rule.Require.AnyAttribute.Select(a => $"`[{a}]`"))}",
            RuleKind.Forbid => $"uses of {string.Join(", ", rule.Forbid!.Namespaces.Select(n => $"`{n}`"))}",
            _ => string.Join(", ", rule.Matches.Select(m => $"`{m}`")),
        };
        string fix = rule.Replace is { } replace ? $" and offers a fix: `{replace}`" : "";
        string examples = outcome.Status == RuleTestStatus.Passed ? $"Its examples pass against `{project}`." : "It has no examples yet.";
        return $"""
            **{newId} flags {what}** as {(rule.Severity is "error" or "info" ? "an " : "a ")}{rule.Severity}{fix}: "{rule.Message ?? rule.Title}"

            Promoted from the user rule store (`{storeId}`, {RuleLayers.ToLabel(from)}) with `sagaro-rules promote --pr`. {examples}

            Rules are code: review it like code.
            """;
    }

    private sealed record Request(string Id, string? Path, string? Layer, string? Project, bool Pr, string? BaseBranch);
}
