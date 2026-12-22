using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;
using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Cli.Authoring;

/// <summary>
/// Writes a draft as a rule file: a repo rule in <c>&lt;root&gt;/.sagaro/rules/</c>, a project rule next to the csproj, or a
/// rule in one of the user store's layers (docs/store.md).
/// A new rule gets the next free id; a draft that carries the id of an existing rule file overwrites that file (editing).
/// Used by <c>discover --accept</c>, <c>pr-scan --create</c> and serve's <c>createRule</c>.
/// </summary>
internal static class RuleCreator
{
    public static RuleCreation Create(RuleDraft draft, RuleLayer layer, string? projectPath, string root, IReadOnlyList<Project> projects, bool dryRun, RuleSources? sources = null) =>
        Create(ProtocolMapper.FromDraft(draft), layer, projectPath, root, projects, dryRun, draft.CreatedFrom is null ? null : "# Created by Sagaro Rules from " + draft.CreatedFrom, sources);

    /// <summary>
    /// Writes <paramref name="draft"/> at <paramref name="layer"/>. Store layers (global, user repo, user project) need
    /// <paramref name="sources"/> with a store; their new ids come from <c>SR4000</c>-<c>SR4999</c>, the repo's from
    /// <c>SR0001</c>-<c>SR3999</c>, never clashing with an id the repo or the store already uses.
    /// </summary>
    public static RuleCreation Create(RuleDraftDto draft, RuleLayer layer, string? projectPath, string root, IReadOnlyList<Project> projects, bool dryRun, string? headerComment = null, RuleSources? sources = null)
    {
        (string? folder, string? refusal) = TargetFolder(layer, projectPath, root, sources);
        if (folder is null)
        {
            return RuleCreation.Failure(refusal!);
        }

        string? wantedId = string.IsNullOrWhiteSpace(draft.Id) ? null : RuleIds.Normalize(draft.Id);
        if (wantedId is not null && !RuleIds.IsRuleId(wantedId))
        {
            return RuleCreation.Failure($"'{draft.Id}' can't be a rule id. Use {RuleIds.PoolFirstId} to {RuleIds.PoolLastId}, or leave it empty for the next free one.");
        }

        IReadOnlyList<KnownRule> known = KnownRules(layer == RuleLayer.Project ? projectPath : null, root, projects, sources);
        if (RuleIds.IsInPackPool(wantedId) && (RuleLayers.IsStore(layer) || known.All(k => k.Id != wantedId)))
        {
            return RuleCreation.Failure(RuleLayers.IsStore(layer)
                ? $"{wantedId} is a rule pack's rule, and your store ranks below packs. Override it in the repo or project layer."
                : $"{wantedId} is an id for rule packs, and no pack the loaded projects reference has it. Leave the id empty for the next free one.");
        }

        RuleFile? existing = wantedId is null ? null : FileToEdit(wantedId, folder, layer, known);
        string id = wantedId ?? RuleFilePlacement.NextFreeId(TakenIds(folder, layer, known, sources), layer);
        string path = existing?.Path ?? Path.Combine(folder, RuleFilePlacement.FileName(id, string.IsNullOrWhiteSpace(draft.Title) ? id : draft.Title!));
        string content = ProtocolMapper.ToYaml(draft, id, headerComment ?? (existing is null ? "# Created by Sagaro Rules" : null));
        if (!dryRun)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            if (sources is { Store: { } store, Repo: { } repo })
            {
                store.Remember(repo);
            }
        }

        RuleLayer actualLayer = existing?.Layer ?? layer;
        string? actualProject = actualLayer == RuleLayer.Project && existing is not null
            ? projects.FirstOrDefault(p => p.FilePath is not null && IsIn(existing.Path, SagaroRoot.RulesFolder(Path.GetDirectoryName(p.FilePath)!)))?.FilePath ?? projectPath
            : projectPath;
        return RuleCreation.Success(id, path, content, ProjectsToReload(draft, actualLayer, actualProject, root, projects), actualLayer);
    }

    /// <summary>The folder a new rule at <paramref name="layer"/> goes in, or why it can't go there.</summary>
    private static (string? Folder, string? Refusal) TargetFolder(RuleLayer layer, string? projectPath, string root, RuleSources? sources)
    {
        if (RuleLayers.IsProjectLayer(layer) && string.IsNullOrWhiteSpace(projectPath))
        {
            return (null, "A project rule needs its project. Pick the project (its .csproj) the rule is for.");
        }

        if (layer == RuleLayer.Pack)
        {
            return (null, "A rule pack's files belong to its package. Override the rule in the repo or project layer.");
        }

        if (!RuleLayers.IsStore(layer))
        {
            return (SagaroRoot.RulesFolder(layer == RuleLayer.Project ? DirectoryOf(projectPath!) : root), null);
        }

        if (sources is not { Store: { } store, Repo: not null })
        {
            return (null, $"The user rule store is {UserStore.SwitchedOff}, so a store rule can't be written. Pick the repo or project layer.");
        }

        // The user repo and project layers live under the repo's key: never under a guess (git didn't answer in time).
        if (layer != RuleLayer.Global && sources.KnownRepo() is { KeyKnown: false })
        {
            return (null, RepoIdentity.UnknownKeyMessage);
        }

        RepoIdentity repo = sources.Repo;
        string? projectFolder = layer == RuleLayer.UserProject ? StoreLayout.ProjectFolderKey(repo.Root, DirectoryOf(projectPath!)) : null;
        return layer == RuleLayer.UserProject && projectFolder is null
            ? (null, $"{Path.GetFileName(projectPath)} isn't in the repo at {repo.Root}, so it has no user project layer.")
            : (store.Layout.RulesFolder(layer, repo.Key, projectFolder), null);
    }

    /// <summary>Every rule file whose id a new rule must not take, with the layer it is at: the repo's, its packs', then the store's for it.</summary>
    private static List<KnownRule> KnownRules(string? projectPath, string root, IReadOnlyList<Project> projects, RuleSources? sources)
    {
        HashSet<string> baseDirectories = new(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) };
        if (projectPath is not null)
        {
            baseDirectories.Add(DirectoryOf(projectPath));
        }

        foreach (Project project in projects)
        {
            baseDirectories.UnionWith(ProjectRules.BaseDirectories(project));
        }

        if (projects.Count == 0)
        {
            baseDirectories.UnionWith(ProjectRules.FoldersWithRules(root, depth: 6));
        }

        List<RuleFile> files = [.. ProjectRules.Read(baseDirectories).Select(f => new RuleFile(f.Path, f.Text, IsIn(f.Path, SagaroRoot.RulesFolder(root)) ? RuleLayer.Repo : RuleLayer.Project))];
        files.AddRange(projects.SelectMany(RulePacks.FilesFor).DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase));
        if (sources is { Store: { } store, Repo: { } repo })
        {
            files.AddRange(store.AllRuleFilesFor(repo).Select(f => f.File));
        }

        return [.. files.Select(f => new KnownRule(f, RuleParser.Parse(f.Path, f.Text).Rule is { } rule ? RuleIds.Normalize(rule.Id) : null))];
    }

    /// <summary>
    /// The file a draft with the id of an existing rule overwrites: the one in the target folder, else (as before the
    /// store) any rule file in the repo for a repo or project draft. A store file is only edited at its own layer, and a pack's file never: a repo
    /// rule with a store or pack rule's id (<c>enabled: false</c> for a global rule, say) is a new file that overrides it, never
    /// the store file.
    /// </summary>
    private static RuleFile? FileToEdit(string id, string folder, RuleLayer layer, IReadOnlyList<KnownRule> known)
    {
        List<RuleFile> sameId = [.. known.Where(k => k.Id == id).Select(k => k.File)];
        return sameId.LastOrDefault(f => IsIn(f.Path, folder))
            ?? (RuleLayers.IsStore(layer) ? null : sameId.FirstOrDefault(f => f.Layer is RuleLayer.Repo or RuleLayer.Project));
    }

    /// <summary>Ids (and file names that start with one) that are in use, in broken files too; a global rule's must be free in the whole store.</summary>
    private static IEnumerable<string> TakenIds(string folder, RuleLayer layer, IReadOnlyList<KnownRule> known, RuleSources? sources) =>
    [
        .. RuleFilePlacement.FilesOnDisk(folder),
        .. known.Select(k => k.File.Path),
        .. known.Select(k => k.Id).OfType<string>(),
        .. layer == RuleLayer.Global && sources?.Store is { } store ? store.AllStoreIds() : [],
    ];

    /// <summary>The csproj files whose rules change: the project itself, or every project the repo rule reaches (and its scope allows).</summary>
    private static IReadOnlyList<string> ProjectsToReload(RuleDraftDto draft, RuleLayer layer, string? projectPath, string root, IReadOnlyList<Project> projects)
    {
        if (RuleLayers.IsProjectLayer(layer))
        {
            return projectPath is null ? [] : [Path.GetFullPath(projectPath)];
        }

        if (RuleLayers.IsStore(layer))
        {
            // A store rule reaches every project in the repo (when the build reads the store), not only those under the Sagaro root.
            return [.. projects.Where(p => p.FilePath is not null).Select(p => p.FilePath!).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
        }

        List<Glob> scope = [];
        foreach (string pattern in draft.Scope?.Projects ?? [])
        {
            if (Glob.TryParse(pattern, out Glob? glob, out _))
            {
                scope.Add(glob!);
            }
        }

        return ProjectsUnderRoot(root, projects, p => scope.Count == 0 || scope.Any(g => g.IsMatch(p.AssemblyName)));
    }

    /// <summary>The csproj files of the projects whose rule root is <paramref name="root"/> (they read its <c>.sagaro</c>), sorted.</summary>
    public static IReadOnlyList<string> ProjectsUnderRoot(string root, IReadOnlyList<Project> projects, Func<Project, bool>? filter = null)
    {
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        return [.. projects
            .Where(p => p.FilePath is not null)
            .Where(p => ProjectRules.BaseDirectories(p).Contains(fullRoot, StringComparer.OrdinalIgnoreCase))
            .Where(p => filter is null || filter(p))
            .Select(p => p.FilePath!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    private static string DirectoryOf(string projectPath) => Path.GetDirectoryName(Path.GetFullPath(projectPath))!;

    private static bool IsIn(string file, string folder) =>
        Path.GetFullPath(file).StartsWith(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>A rule file and its id (null when the file has none, or can't be read).</summary>
    private sealed record KnownRule(RuleFile File, string? Id);
}
