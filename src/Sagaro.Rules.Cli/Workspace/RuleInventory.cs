using Sagaro.Rules.Cli.Authoring;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// Every rule in a repo and in the store for it, with its layer and whether it runs, found from disk without loading
/// the solution (so it is fast enough for <c>list</c>, <c>export</c> and Claude's session hook). Project layers are found
/// by their folders: a <c>.sagaro/rules/</c> below the root, or a user project folder in the store.
/// </summary>
internal sealed class RuleInventory
{
    private RuleInventory(string root, RepoIdentity? repo, UserStore? store, IReadOnlyList<InventoryRule> rules, IReadOnlyList<RuleShadowing> shadowed, IReadOnlyList<RuleLoadError> errors)
    {
        Root = root;
        Repo = repo;
        Store = store;
        Rules = rules;
        Shadowed = shadowed;
        Errors = errors;
    }

    /// <summary>The Sagaro root (or git root, or the folder scanned).</summary>
    public string Root { get; }

    public RepoIdentity? Repo { get; }

    public UserStore? Store { get; }

    /// <summary>Every rule file that parsed, sorted by id then layer.</summary>
    public IReadOnlyList<InventoryRule> Rules { get; }

    /// <summary>Store rules an in-repo rule hides (same id, or the same rule), once each.</summary>
    public IReadOnlyList<RuleShadowing> Shadowed { get; }

    /// <summary>Rule file problems (SR9999), once each.</summary>
    public IReadOnlyList<RuleLoadError> Errors { get; }

    /// <summary>The rules that run somewhere in the repo.</summary>
    public IEnumerable<InventoryRule> Active => Rules.Where(r => r.Status == InventoryStatus.Active);

    public static RuleInventory Scan(string directory, UserStore? store)
    {
        string start = Path.GetFullPath(File.Exists(directory) ? Path.GetDirectoryName(directory)! : directory);
        string? gitRoot = RepoIdentity.FindGitRoot(start);
        string root = SagaroRoot.Find(start) ?? gitRoot ?? start;
        RepoIdentity? repo = null;
        if (store is not null)
        {
            repo = RepoIdentity.Resolve(root, root);
            store.Remember(repo);
        }

        // Folders: the root (repo layer) and every project folder with its own .sagaro/rules (project layer).
        string rootFull = root.TrimEnd(Path.DirectorySeparatorChar);
        List<RuleFile> repoWide = [.. ProjectRules.Read([rootFull]).Select(f => new RuleFile(f.Path, f.Text, RuleLayer.Repo))];
        Dictionary<string, List<RuleFile>> byProject = new(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in RuleCreator.FoldersWithRules(root, depth: 6).Where(f => !string.Equals(f, rootFull, StringComparison.OrdinalIgnoreCase)))
        {
            byProject[folder] = [.. ProjectRules.Read([folder]).Select(f => new RuleFile(f.Path, f.Text, RuleLayer.Project))];
        }

        if (store is not null && repo is not null)
        {
            foreach ((RuleFile file, string? projectFolder) in store.AllRuleFilesFor(repo))
            {
                if (projectFolder is null)
                {
                    repoWide.Add(file);
                    continue;
                }

                string projectDirectory = Path.GetFullPath(file.BaseDirectory!).TrimEnd(Path.DirectorySeparatorChar);
                if (!byProject.TryGetValue(projectDirectory, out List<RuleFile>? list))
                {
                    byProject[projectDirectory] = list = [];
                }

                list.Add(file);
            }
        }

        // Load the repo-wide set, and each project's set on top of it, the way a project in that folder would.
        Dictionary<string, (Rule Rule, string? Project)> all = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> active = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, RuleShadowing> shadowed = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, RuleLoadError> errors = new(StringComparer.Ordinal);
        void Take(IReadOnlyList<RuleFile> files, string? projectDirectory)
        {
            RuleLoadResult loaded = RuleLoader.Load(files);
            foreach (Rule rule in loaded.All)
            {
                if (!all.ContainsKey(rule.Path) || (projectDirectory is not null && RuleLayers.IsProjectLayer(rule.Layer)))
                {
                    all[rule.Path] = (rule, RuleLayers.IsProjectLayer(rule.Layer) ? projectDirectory : null);
                }
            }

            active.UnionWith(loaded.Rules.Select(r => r.Path));
            foreach (RuleShadowing s in loaded.Shadowed)
            {
                shadowed.TryAdd(s.Shadowed.Path + "|" + s.By.Path, s);
            }

            foreach (RuleLoadError e in loaded.Errors)
            {
                errors.TryAdd(e.Key, e);
            }
        }

        Take(repoWide, null);
        foreach (KeyValuePair<string, List<RuleFile>> project in byProject.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            Take([.. repoWide, .. project.Value], project.Key);
        }

        List<InventoryRule> rules = [];
        foreach ((Rule rule, string? project) in all.Values)
        {
            RuleShadowing? hidden = shadowed.Values.FirstOrDefault(s => string.Equals(s.Shadowed.Path, rule.Path, StringComparison.OrdinalIgnoreCase));
            InventoryStatus status = active.Contains(rule.Path) ? InventoryStatus.Active
                : !rule.Enabled ? InventoryStatus.Disabled
                : hidden is { Kind: RuleShadowKind.Duplicate } ? InventoryStatus.Duplicate
                : hidden is not null ? InventoryStatus.Shadowed
                : errors.Values.Any(e => !e.IsWarning && string.Equals(e.Path, rule.Path, StringComparison.OrdinalIgnoreCase)) ? InventoryStatus.Broken
                : InventoryStatus.Overridden;
            rules.Add(new InventoryRule(rule, project, status, hidden?.By));
        }

        return new RuleInventory(
            root,
            repo,
            store,
            [.. rules.OrderBy(r => r.Rule.Id, StringComparer.Ordinal).ThenBy(r => RuleLayers.Precedence(r.Rule.Layer)).ThenBy(r => r.Rule.Path, StringComparer.OrdinalIgnoreCase)],
            [.. shadowed.Values.OrderBy(s => s.Shadowed.Id, StringComparer.Ordinal)],
            [.. errors.Values.OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Line)]);
    }

    /// <summary>Where a rule file is, as people read it: repo-relative, or <c>user store: repos/.../x.yaml</c>.</summary>
    public string Display(Rule rule) =>
        rule.IsFromStore && Store is not null
            ? "user store: " + Path.GetRelativePath(Store.Home, rule.Path).Replace('\\', '/')
            : RepoPath.Relative(Root, rule.Path);

    /// <summary>Any rule file's path as people read it (store files as <c>user store: ...</c>).</summary>
    public string DisplayPath(string path) =>
        Store is not null && Path.GetFullPath(path).StartsWith(Store.Home + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? "user store: " + Path.GetRelativePath(Store.Home, path).Replace('\\', '/')
            : RepoPath.Relative(Root, path);

    /// <summary>The project a project-layer rule applies to (its folder relative to the root), or "all projects".</summary>
    public string AppliesTo(InventoryRule rule) =>
        rule.ProjectDirectory is null ? "all projects" : RepoPath.Relative(Repo?.Root ?? Root, rule.ProjectDirectory);
}

/// <summary>One rule file in the inventory.</summary>
internal sealed record InventoryRule(Rule Rule, string? ProjectDirectory, InventoryStatus Status, Rule? HiddenBy);

internal enum InventoryStatus
{
    /// <summary>Runs (in every project, or in its project).</summary>
    Active,

    /// <summary>A higher layer has the same id (normal layering).</summary>
    Overridden,

    /// <summary>A store rule an in-repo rule with the same id hides (a warning).</summary>
    Shadowed,

    /// <summary>A store rule that is the same rule as an in-repo rule (skipped).</summary>
    Duplicate,

    /// <summary><c>enabled: false</c>.</summary>
    Disabled,

    /// <summary>Can't run (SR9999).</summary>
    Broken,
}
