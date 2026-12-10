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
    private readonly Func<RepoIdentity, RepoIdentity> _resolveAgain;

    public RuleSources(UserStore? store, RepoIdentity? repo)
        : this(store, repo, r => RepoIdentity.Resolve(r.Root, r.Root))
    {
    }

    /// <summary>As above, with how to ask git again for a repo whose key wasn't known (tests pass a git that stays silent).</summary>
    internal RuleSources(UserStore? store, RepoIdentity? repo, Func<RepoIdentity, RepoIdentity> resolveAgain)
    {
        Store = store;
        Repo = repo;
        _resolveAgain = resolveAgain;
    }

    /// <summary>Repo rules only (the store is off, or not wanted).</summary>
    public static RuleSources RepoOnly { get; } = new(null, null);

    /// <summary>The user store, or null when it is switched off.</summary>
    public UserStore? Store { get; }

    /// <summary>The repo the workspace is in, as the store keys it (null without a store).</summary>
    public RepoIdentity? Repo { get; private set; }

    /// <summary>
    /// The repo, asking git again if its key wasn't known when the workspace loaded (git was slow). Writers call this
    /// before writing under the key; it is still unknown (<see cref="RepoIdentity.KeyKnown"/> false) if git is still slow.
    /// </summary>
    public RepoIdentity? KnownRepo()
    {
        if (Repo is { KeyKnown: false } guess && Store is { } store)
        {
            RepoIdentity again = _resolveAgain(guess);
            if (again.KeyKnown)
            {
                Repo = again;
                store.Remember(again);
            }
        }

        return Repo;
    }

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
