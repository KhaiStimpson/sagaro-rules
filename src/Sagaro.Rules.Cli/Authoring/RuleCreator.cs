using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;

namespace Sagaro.Rules.Cli.Authoring;

/// <summary>
/// Writes a draft as a rule file: a repo rule in <c>&lt;root&gt;/.sagaro/rules/</c>, or a project rule next to the csproj.
/// A new rule gets the next free id; a draft that carries the id of an existing rule file overwrites that file (editing).
/// Used by <c>discover --accept</c>, <c>pr-scan --create</c> and serve's <c>createRule</c>.
/// </summary>
internal static class RuleCreator
{
    public static RuleCreation Create(RuleDraft draft, RuleLayer layer, string? projectPath, string root, IReadOnlyList<Project> projects, bool dryRun) =>
        Create(ProtocolMapper.FromDraft(draft), layer, projectPath, root, projects, dryRun, draft.CreatedFrom is null ? null : "# Created by Sagaro Rules from " + draft.CreatedFrom);

    public static RuleCreation Create(RuleDraftDto draft, RuleLayer layer, string? projectPath, string root, IReadOnlyList<Project> projects, bool dryRun, string? headerComment = null)
    {
        if (layer == RuleLayer.Project && string.IsNullOrWhiteSpace(projectPath))
        {
            return RuleCreation.Failure("A project rule needs its project. Pick the project (its .csproj) the rule is for.");
        }

        string folder = layer == RuleLayer.Project
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(projectPath!))!, ".sagaro", "rules")
            : Path.Combine(root, ".sagaro", "rules");

        HashSet<string> baseDirectories = new(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) };
        if (layer == RuleLayer.Project)
        {
            baseDirectories.Add(Path.GetDirectoryName(Path.GetFullPath(projectPath!))!);
        }

        foreach (Project project in projects)
        {
            baseDirectories.UnionWith(ProjectRules.BaseDirectories(project));
        }

        if (projects.Count == 0)
        {
            baseDirectories.UnionWith(FoldersWithRules(root, depth: 6));
        }

        List<string> taken = [.. RuleFileWriter.FilesOnDisk(folder).Select(f => Path.GetFileName(f))];
        string? existingPath = null;
        string? wantedId = string.IsNullOrWhiteSpace(draft.Id) ? null : RuleIds.Normalize(draft.Id);
        foreach (RuleFile file in ProjectRules.Read(baseDirectories))
        {
            taken.Add(Path.GetFileName(file.Path));
            if (RuleParser.Parse(file.Path, file.Text).Rule is { } rule)
            {
                string id = RuleIds.Normalize(rule.Id);
                taken.Add(id);
                if (id == wantedId && (existingPath is null || IsIn(file.Path, folder)))
                {
                    existingPath = file.Path;
                }
            }
        }

        if (wantedId is not null && !RuleIds.IsInPool(wantedId))
        {
            return RuleCreation.Failure($"'{draft.Id}' can't be a rule id. Use {RuleIds.PoolFirstId} to {RuleIds.PoolLastId}, or leave it empty for the next free one.");
        }

        string ruleId = wantedId ?? RuleFileWriter.NextFreeId(taken);
        string path = existingPath ?? Path.Combine(folder, RuleFileWriter.FileName(ruleId, string.IsNullOrWhiteSpace(draft.Title) ? ruleId : draft.Title!));
        string content = ProtocolMapper.ToYaml(draft, ruleId, headerComment ?? (existingPath is null ? "# Created by Sagaro Rules" : null));
        if (!dryRun)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        RuleLayer actualLayer = existingPath is null ? layer : IsIn(existingPath, Path.Combine(root, ".sagaro", "rules")) ? RuleLayer.Repo : RuleLayer.Project;
        string? actualProject = actualLayer == RuleLayer.Project && existingPath is not null
            ? projects.FirstOrDefault(p => p.FilePath is not null && IsIn(existingPath, Path.Combine(Path.GetDirectoryName(p.FilePath)!, ".sagaro", "rules")))?.FilePath ?? projectPath
            : projectPath;
        return RuleCreation.Success(ruleId, path, content, ProjectsToReload(draft, actualLayer, actualProject, root, projects));
    }

    /// <summary>The csproj files whose rules change: the project itself, or every project the repo rule reaches (and its scope allows).</summary>
    private static IReadOnlyList<string> ProjectsToReload(RuleDraftDto draft, RuleLayer layer, string? projectPath, string root, IReadOnlyList<Project> projects)
    {
        if (layer == RuleLayer.Project)
        {
            return projectPath is null ? [] : [Path.GetFullPath(projectPath)];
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
    private static IEnumerable<string> FoldersWithRules(string root, int depth)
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
