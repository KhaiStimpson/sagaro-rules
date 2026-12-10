using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// Where a loaded workspace's rules come from: the repo's <c>.sagaro/rules/</c> folders (<see cref="ProjectRules"/>) and,
/// unless the store is switched off, the user store's layers for this repo (docs/store.md). Always read from disk, so a
/// rule created after the load counts at once.
/// </summary>
internal sealed class RuleSources
{
    public RuleSources(UserStore? store, RepoIdentity? repo)
    {
        Store = store;
        Repo = repo;
    }

    /// <summary>Repo rules only (the store is off, or not wanted).</summary>
    public static RuleSources RepoOnly { get; } = new(null, null);

    /// <summary>The user store, or null when it is switched off.</summary>
    public UserStore? Store { get; }

    /// <summary>The repo the workspace is in, as the store keys it (null without a store).</summary>
    public RepoIdentity? Repo { get; }

    /// <summary>For a workspace rooted at <paramref name="root"/> (its Sagaro root or solution folder).</summary>
    public static RuleSources For(UserStore? store, string root)
    {
        if (store is null)
        {
            return RepoOnly;
        }

        RepoIdentity repo = RepoIdentity.Resolve(root, root);
        store.Remember(repo);
        return new RuleSources(store, repo);
    }

    /// <summary>Every rule file <paramref name="project"/> loads, each with its layer: the store's, then the repo's.</summary>
    public IReadOnlyList<RuleFile> FilesFor(Project project)
    {
        IReadOnlyList<RuleFile> inRepo = ProjectRules.FilesFor(project);
        if (Store is null || Repo is null)
        {
            return inRepo;
        }

        return [.. Store.RuleFilesFor(Repo, Path.GetDirectoryName(project.FilePath)), .. inRepo];
    }

    public RuleLoadResult Load(Project project) => RuleLoader.Load(FilesFor(project));

    /// <summary>The compiled rules for <paramref name="project"/> (cached on the files' content and layers).</summary>
    public CompiledRuleSet For(Project project) => CompiledRuleSetCache.GetOrCreate(FilesFor(project));

    /// <summary>The compiled rules for <paramref name="project"/> plus one in-memory rule file (a draft being previewed).</summary>
    public CompiledRuleSet WithDraft(Project project, RuleFile draft) =>
        CompiledRuleSet.Create(FilesFor(project).Where(f => !string.Equals(f.Path, draft.Path, StringComparison.OrdinalIgnoreCase)).Append(draft));

    /// <summary>The store's baseline and dismissal files for this repo, if any (merged with the repo's own).</summary>
    public string? StoreBaselineFolder => Store is not null && Repo is not null ? Store.Layout.BaselineFolder(Repo.Key) : null;

    public string? StoreDismissedFile => Store is not null && Repo is not null ? Store.Layout.DismissedFile(Repo.Key) : null;
}
