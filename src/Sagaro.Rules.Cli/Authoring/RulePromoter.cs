using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Commands;
using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Testing;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Authoring;

/// <summary>
/// Moves a store rule into the repo (docs/store.md): a new id from <c>SR0001</c>-<c>SR3999</c>, its examples run against
/// the project, then the store copy removed; or opens a PR with it, and the store copy stays until that merges. Used by
/// the <c>promote</c> command and the MCP <c>promote</c> tool; says what it did on the environment's output.
/// </summary>
internal static class RulePromoter
{
    public static async Task<int> PromoteAsync(CliEnvironment env, PromoteRequest request, CancellationToken cancellationToken)
    {
        if (env.Store is not { } store)
        {
            await env.Error.WriteLineAsync($"promote moves rules out of the user store, and the store is {UserStore.SwitchedOff}.");
            return ExitCodes.UsageError;
        }

        (Promotion? planned, string? error) = Plan(env, store, request);
        if (planned is not { } promotion)
        {
            await env.Error.WriteLineAsync(error);
            return ExitCodes.UsageError;
        }

        (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env, request.Path, cancellationToken);
        if (workspace is null)
        {
            return exitCode;
        }

        using (workspace)
        {
            // The examples run as the repo rule they're about to become, against the project they'll apply to.
            Rule candidate = RuleParser.Parse(promotion.File, promotion.Content).Rule!;
            if (RuleTestRunner.ProjectFor(candidate, workspace.Projects, promotion.ProjectFile) is not { } project)
            {
                await env.Error.WriteLineAsync("There's no C# project to run the rule's examples against.");
                return ExitCodes.UsageError;
            }

            RuleTestOutcome outcome = await RuleTestRunner.RunRuleAsync(candidate, project, cancellationToken);
            if (outcome.Status == RuleTestStatus.Failed)
            {
                await env.Output.WriteLineAsync($"{promotion.StoreId} wasn't promoted: its examples fail against {project.Name}. Nothing changed.");
                foreach (string reason in outcome.Reasons)
                {
                    await env.Output.WriteLineAsync("  " + reason);
                }

                return ExitCodes.Failed;
            }

            bool tested = outcome.Status == RuleTestStatus.Passed;
            return request.PullRequest
                ? await OpenPullRequestAsync(env, promotion, project.Name, tested, request.BaseBranch, cancellationToken)
                : await MoveAsync(env, store, promotion, project.Name, tested, cancellationToken);
        }
    }

    /// <summary>What to write where, or why the rule can't be promoted. Changes nothing.</summary>
    private static (Promotion? Promotion, string? Error) Plan(CliEnvironment env, UserStore store, PromoteRequest request)
    {
        string start = Path.GetFullPath(request.Path ?? env.CurrentDirectory, env.CurrentDirectory);
        RuleInventory inventory = RuleInventory.Scan(start, store);
        string storeId = RuleIds.Normalize(request.Id);
        // The inventory lists the lowest layer first: the copy that runs is the last one (a user repo rule over a global one).
        InventoryRule? entry = inventory.Rules.LastOrDefault(r => r.Rule.IsFromStore && r.Rule.Id == storeId);
        if (entry is null)
        {
            string ids = string.Join(", ", inventory.Rules.Where(r => r.Rule.IsFromStore).Select(r => r.Rule.Id).Distinct());
            return (null, $"Your store has no rule {storeId} for this repo{(ids.Length > 0 ? $" (it has {ids})" : "")}. Run sagaro-rules list to see them.");
        }

        Rule source = entry.Rule;
        RuleLayer layer = request.Layer ?? (source.Layer == RuleLayer.UserProject ? RuleLayer.Project : RuleLayer.Repo);
        string? projectFile = request.Project is { } p ? Path.GetFullPath(p, env.CurrentDirectory)
            : layer == RuleLayer.Project ? ProjectFileIn(entry.ProjectDirectory ?? source.BaseDirectory) : null;
        if (layer == RuleLayer.Project && projectFile is null)
        {
            return (null, $"There's no .csproj in {entry.ProjectDirectory ?? source.BaseDirectory} for a project rule. Pass --project, or promote it to the repo layer.");
        }

        RepoIdentity repo = inventory.Repo!;
        string folder = SagaroRoot.RulesFolder(layer == RuleLayer.Project ? Path.GetDirectoryName(projectFile!)! : SagaroRoot.Find(start) ?? repo.Root);
        string newId = RuleFilePlacement.NextFreeId(inventory.Rules.Select(r => r.Rule.Id).Concat(RuleFilePlacement.FilesOnDisk(folder)), RuleLayer.Repo);
        Rule promoted = RuleParser.Parse(source.Path, File.ReadAllText(source.Path)).Rule!;
        promoted.Id = newId;
        string content = RuleFileWriter.Render(promoted, $"# Promoted from the user store ({storeId}, {RuleLayers.ToLabel(source.Layer)})");
        string file = Path.Combine(folder, RuleFilePlacement.FileName(newId, promoted.Title.Length > 0 ? promoted.Title : newId));
        return (new Promotion(source, storeId, promoted, layer, projectFile, file, content, repo), null);
    }

    private static async Task<int> OpenPullRequestAsync(CliEnvironment env, Promotion promotion, string project, bool tested, string? baseBranch, CancellationToken cancellationToken)
    {
        string newId = promotion.Promoted.Id;
        string relative = Path.GetRelativePath(promotion.Repo.Root, promotion.File).Replace('\\', '/');
        string title = $"feat(rules): add {newId} {promotion.Promoted.Title}".TrimEnd();
        string branch = "sagaro-rules/" + Path.GetFileNameWithoutExtension(promotion.File);
        (string? url, string? error) = await env.PullRequests.OpenAsync(new RulePullRequest(promotion.Repo.Root, relative, promotion.Content, branch, title, PullRequestBody(promotion, project, tested), baseBranch), cancellationToken);
        if (url is null)
        {
            await env.Error.WriteLineAsync(error);
            return ExitCodes.Failed;
        }

        await env.Output.WriteLineAsync($"Opened {url}: {newId} ({relative}) on {branch}. {ExamplesNote(project, tested)}");
        await env.Output.WriteLineAsync($"Your store keeps {promotion.StoreId} until the PR merges; after that it's the same rule as {newId} and is skipped.");
        return ExitCodes.Ok;
    }

    private static async Task<int> MoveAsync(CliEnvironment env, UserStore store, Promotion promotion, string project, bool tested, CancellationToken cancellationToken)
    {
        string newId = promotion.Promoted.Id;
        Directory.CreateDirectory(Path.GetDirectoryName(promotion.File)!);
        await File.WriteAllTextAsync(promotion.File, promotion.Content, cancellationToken);

        // A global rule belongs to every repo the store knows: it stays, and here it's now the same rule as the
        // promoted one, so it's skipped. Only this repo's own store copy (user repo or user project) moves.
        bool keptGlobal = promotion.Source.Layer == RuleLayer.Global;
        if (!keptGlobal)
        {
            File.Delete(promotion.Source.Path);
        }

        string storeBaseline = store.Layout.BaselineFile(promotion.Repo.Key, promotion.StoreId);
        bool hadBaseline = File.Exists(storeBaseline);
        if (hadBaseline)
        {
            File.Delete(storeBaseline);
        }

        store.Remember(promotion.Repo);
        string fromStore = keptGlobal
            ? $"{promotion.StoreId} stays in your store's global layer for your other repos; here it's the same rule as {newId} and is skipped."
            : "removed it from your store.";
        await env.Output.WriteLineAsync($"Promoted {promotion.StoreId} to {newId} in {RepoPath.Relative(promotion.Repo.Root, promotion.File)} ({RuleLayers.ToLabel(promotion.Layer)} layer){(keptGlobal ? "." : " and")} {fromStore} {ExamplesNote(project, tested)}");
        if (hadBaseline)
        {
            await env.Output.WriteLineAsync($"Its store baseline was removed (fingerprints include the rule id). Record one for the repo with: sagaro-rules baseline {newId}");
        }

        await env.Output.WriteLineAsync("Commit it and open a PR: rules are reviewed like code.");
        return ExitCodes.Ok;
    }

    private static string? ProjectFileIn(string directory)
    {
        string folder = directory.Replace('/', Path.DirectorySeparatorChar);
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.csproj").Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault() : null;
    }

    private static string ExamplesNote(string project, bool tested) =>
        tested ? $"Its examples pass against {project}." : "It has no examples to run; add some (bad and good) so CI tests it.";

    private static string PullRequestBody(Promotion promotion, string project, bool tested)
    {
        Rule rule = promotion.Promoted;
        string what = rule.Kind switch
        {
            RuleKind.Require => $"every `{rule.Require!.On}` without one of {string.Join(", ", rule.Require.AnyAttribute.Select(a => $"`[{a}]`"))}",
            RuleKind.Forbid => $"uses of {string.Join(", ", rule.Forbid!.Namespaces.Select(n => $"`{n}`"))}",
            _ => string.Join(", ", rule.Matches.Select(m => $"`{m}`")),
        };
        string fix = rule.Replace is { } replace ? $" and offers a fix: `{replace}`" : "";
        string examples = tested ? $"Its examples pass against `{project}`." : "It has no examples yet.";
        return $"""
            **{rule.Id} flags {what}** as {(rule.Severity is "error" or "info" ? "an " : "a ")}{rule.Severity}{fix}: "{rule.Message ?? rule.Title}"

            Promoted from the user rule store (`{promotion.StoreId}`, {RuleLayers.ToLabel(promotion.Source.Layer)}) with `sagaro-rules promote --pr`. {examples}

            Rules are code: review it like code.
            """;
    }

    /// <summary>The store rule, the repo rule it becomes, and the file that goes in.</summary>
    private sealed record Promotion(Rule Source, string StoreId, Rule Promoted, RuleLayer Layer, string? ProjectFile, string File, string Content, RepoIdentity Repo);
}

/// <param name="Id">The store rule.</param>
/// <param name="Path">The solution or folder (null: the current folder).</param>
/// <param name="Layer">Repo or project (null: project for a user project rule, else repo).</param>
/// <param name="Project">For the project layer: the csproj (null: the user project rule's own).</param>
/// <param name="PullRequest">Open a PR instead of writing into the checkout.</param>
/// <param name="BaseBranch">With a PR: its target (null: origin's default branch).</param>
internal sealed record PromoteRequest(string Id, string? Path = null, RuleLayer? Layer = null, string? Project = null, bool PullRequest = false, string? BaseBranch = null);
