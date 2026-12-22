using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// The repo's rule files a project runs (the store's come from <see cref="RuleSources"/>), read from disk so a rule created or edited after the load counts at once.
/// The folders are the ones the package wires in: the project's own <c>.sagaro/rules/</c>, the root's (found as the
/// package finds it), and any other <c>.sagaro/rules/</c> folder the project's AdditionalFiles already point at.
/// </summary>
internal static class ProjectRules
{
    /// <summary>The folders (each holding a <c>.sagaro</c> folder) whose rules apply to <paramref name="project"/>.</summary>
    public static IReadOnlyList<string> BaseDirectories(Project project)
    {
        List<string> folders = [];
        if (Path.GetDirectoryName(project.FilePath) is { } projectDirectory)
        {
            folders.Add(projectDirectory);
            if (SagaroRoot.ForProject(projectDirectory) is { } root)
            {
                folders.Add(root);
            }
        }

        foreach (TextDocument document in project.AdditionalDocuments)
        {
            if (document.FilePath is { } path && RuleLoader.IsRuleFile(path))
            {
                folders.Add(RulePaths.BaseDirectoryOf(path).Replace('/', Path.DirectorySeparatorChar));
            }
        }

        return [.. folders.Select(f => Path.GetFullPath(f).TrimEnd(Path.DirectorySeparatorChar)).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Every <c>*.yaml</c>/<c>*.yml</c> under each folder's <c>.sagaro/rules/</c>, in path order (layers from the paths).</summary>
    public static IReadOnlyList<RuleFile> Read(IEnumerable<string> baseDirectories) => Read(baseDirectories, projectDirectory: null);

    /// <summary>
    /// As <see cref="Read(IEnumerable{string})"/>, with explicit layers: the folder <paramref name="projectDirectory"/> is
    /// the project layer, every other folder the repo layer.
    /// </summary>
    public static IReadOnlyList<RuleFile> Read(IEnumerable<string> baseDirectories, string? projectDirectory)
    {
        List<RuleFile> files = [];
        foreach (string baseDirectory in baseDirectories)
        {
            string folder = SagaroRoot.RulesFolder(baseDirectory);
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yml", StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    RuleLayer? layer = projectDirectory is null ? null
                        : string.Equals(Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(projectDirectory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
                            ? RuleLayer.Project
                            : RuleLayer.Repo;
                    files.Add(new RuleFile(file, File.ReadAllText(file), layer));
                }
                catch (IOException)
                {
                    // Being written right now; the next change event reads it again.
                }
            }
        }

        return files;
    }

    /// <summary>The repo's rule files for <paramref name="project"/>: its own folder is the project layer, the others the repo layer. The rule packs it references come first. The store is added by <see cref="RuleSources"/>.</summary>
    public static IReadOnlyList<RuleFile> FilesFor(Project project) =>
        [.. RulePacks.FilesFor(project), .. Read(BaseDirectories(project), Path.GetDirectoryName(project.FilePath))];

    /// <summary>Folders under <paramref name="root"/> holding <c>.sagaro/rules</c> (when no workspace is loaded), skipping build output.</summary>
    public static IEnumerable<string> FoldersWithRules(string root, int depth) =>
        SourceFolders(root, depth).Where(HasRules);

    public static bool HasRules(string folder) => Directory.Exists(SagaroRoot.RulesFolder(folder));

    /// <summary><paramref name="root"/> and the folders below it that can hold projects (build output and tool folders skipped).</summary>
    public static IEnumerable<string> SourceFolders(string root, int depth)
    {
        yield return Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);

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

            foreach (string folder in SourceFolders(child, depth - 1))
            {
                yield return folder;
            }
        }
    }
}
