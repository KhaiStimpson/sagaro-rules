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
        if (RuleLayers.IsProjectLayer(layer) && string.IsNullOrWhiteSpace(projectPath))
        {
            return RuleCreation.Failure("A project rule needs its project. Pick the project (its .csproj) the rule is for.");
        }

        bool store = RuleLayers.IsStore(layer);
        if (store && (sources?.Store is null || sources.Repo is null))
        {
            return RuleCreation.Failure("The user rule store is switched off (--no-store, SAGARO_NO_STORE or store.enabled: false), so a store rule can't be written. Pick the repo or project layer.");
        }

        // The user repo and project layers live under the repo's key: never under a guess (git didn't answer in time).
        if (store && layer != RuleLayer.Global && sources!.KnownRepo() is { KeyKnown: false })
        {
            return RuleCreation.Failure(RepoIdentity.UnknownKeyMessage);
        }

        string? projectDirectory = projectPath is null ? null : Path.GetDirectoryName(Path.GetFullPath(projectPath));
        string folder;
        if (store)
        {
            string? projectFolder = null;
            if (layer == RuleLayer.UserProject && (projectFolder = StoreLayout.ProjectFolderKey(sources!.Repo!.Root, projectDirectory!)) is null)
            {
                return RuleCreation.Failure($"{Path.GetFileName(projectPath)} isn't in the repo at {sources.Repo.Root}, so it has no user project layer.");
            }

            folder = sources!.Store!.Layout.RulesFolder(layer, sources.Repo!.Key, projectFolder);
        }
        else
        {
            folder = layer == RuleLayer.Project ? Path.Combine(projectDirectory!, ".sagaro", "rules") : Path.Combine(root, ".sagaro", "rules");
        }

        HashSet<string> baseDirectories = new(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) };
        if (layer == RuleLayer.Project)
        {
            baseDirectories.Add(projectDirectory!);
        }

        foreach (Project project in projects)
        {
            baseDirectories.UnionWith(ProjectRules.BaseDirectories(project));
        }

        if (projects.Count == 0)
        {
            baseDirectories.UnionWith(FoldersWithRules(root, depth: 6));
        }

        // Every rule file whose id a new rule must not take, with the layer it is at.
        List<RuleFile> known = [.. ProjectRules.Read(baseDirectories).Select(f => new RuleFile(f.Path, f.Text, IsIn(f.Path, Path.Combine(root, ".sagaro", "rules")) ? RuleLayer.Repo : RuleLayer.Project))];
        List<string> taken = [.. RuleFilePlacement.FilesOnDisk(folder).Select(f => Path.GetFileName(f))];
        if (sources?.Store is { } userStore && sources.Repo is { } repo)
        {
            known.AddRange(userStore.AllRuleFilesFor(repo).Select(f => f.File));
            if (layer == RuleLayer.Global)
            {
                taken.AddRange(userStore.AllStoreIds());
            }
        }

        string? existingPath = null;
        RuleLayer? existingLayer = null;
        string? wantedId = string.IsNullOrWhiteSpace(draft.Id) ? null : RuleIds.Normalize(draft.Id);
        foreach (RuleFile file in known)
        {
            taken.Add(Path.GetFileName(file.Path));
            if (RuleParser.Parse(file.Path, file.Text).Rule is { } rule)
            {
                string id = RuleIds.Normalize(rule.Id);
                taken.Add(id);
                // Editing: the file in the target folder, else (as before the store) any rule file in the repo for a
                // repo or project draft. A store file is only edited at its own layer: a repo rule with a store rule's
                // id (enabled: false for a global rule, say) is a new file that overrides it, never the store file.
                bool editable = IsIn(file.Path, folder) || (!store && file.Layer is not RuleLayer.Global and not RuleLayer.UserRepo and not RuleLayer.UserProject);
                if (id == wantedId && editable && (existingPath is null || IsIn(file.Path, folder)))
                {
                    existingPath = file.Path;
                    existingLayer = file.Layer;
                }
            }
        }

        if (wantedId is not null && !RuleIds.IsInPool(wantedId))
        {
            return RuleCreation.Failure($"'{draft.Id}' can't be a rule id. Use {RuleIds.PoolFirstId} to {RuleIds.PoolLastId}, or leave it empty for the next free one.");
        }

        string ruleId = wantedId ?? RuleFilePlacement.NextFreeId(taken, layer);
        string path = existingPath ?? Path.Combine(folder, RuleFilePlacement.FileName(ruleId, string.IsNullOrWhiteSpace(draft.Title) ? ruleId : draft.Title!));
        string content = ProtocolMapper.ToYaml(draft, ruleId, headerComment ?? (existingPath is null ? "# Created by Sagaro Rules" : null));
        if (!dryRun)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            if (sources?.Store is { } written && sources.Repo is { } writtenRepo)
            {
                written.Remember(writtenRepo);
            }
        }

        RuleLayer actualLayer = existingLayer ?? layer;
        string? actualProject = actualLayer == RuleLayer.Project && existingPath is not null
            ? projects.FirstOrDefault(p => p.FilePath is not null && IsIn(existingPath, Path.Combine(Path.GetDirectoryName(p.FilePath)!, ".sagaro", "rules")))?.FilePath ?? projectPath
            : projectPath;
        return RuleCreation.Success(ruleId, path, content, ProjectsToReload(draft, actualLayer, actualProject, root, projects), actualLayer);
    }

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

    /// <summary>Folders under <paramref name="root"/> holding <c>.sagaro/rules</c> (when no workspace is loaded), skipping build output.</summary>
    internal static IEnumerable<string> FoldersWithRules(string root, int depth)
    {
        if (Directory.Exists(Path.Combine(root, ".sagaro", "rules")))
        {
            yield return Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        }

        if (depth == 0)
        {
            yield break;
        }

        IEnumerable<string> children;
        try
        {
            children = Directory.GetDirectories(root);
        }
        catch (UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (string child in children)
        {
            string name = Path.GetFileName(child);
            if (name is "bin" or "obj" or "node_modules" or ".git" or ".vs" or ".sagaro")
            {
                continue;
            }

            foreach (string folder in FoldersWithRules(child, depth - 1))
            {
                yield return folder;
            }
        }
    }

    private static bool IsIn(string file, string folder) =>
        Path.GetFullPath(file).StartsWith(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
