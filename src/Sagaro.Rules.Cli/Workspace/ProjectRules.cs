using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// The rule files a project runs, read from disk so a rule created or edited after the load counts at once.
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

    /// <summary>Every <c>*.yaml</c>/<c>*.yml</c> under each folder's <c>.sagaro/rules/</c>, in path order.</summary>
    public static IReadOnlyList<RuleFile> Read(IEnumerable<string> baseDirectories)
    {
        List<RuleFile> files = [];
        foreach (string baseDirectory in baseDirectories)
        {
            string folder = Path.Combine(baseDirectory, ".sagaro", "rules");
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
                    files.Add(new RuleFile(file, File.ReadAllText(file)));
                }
                catch (IOException)
                {
                    // Being written right now; the next change event reads it again.
                }
            }
        }

        return files;
    }

    public static IReadOnlyList<RuleFile> FilesFor(Project project) => Read(BaseDirectories(project));

    /// <summary>The compiled rules for <paramref name="project"/> (cached on the files' content).</summary>
    public static CompiledRuleSet For(Project project) => CompiledRuleSetCache.GetOrCreate(FilesFor(project));

    /// <summary>The compiled rules for <paramref name="project"/> plus one in-memory rule file (a draft being previewed).</summary>
    public static CompiledRuleSet WithDraft(Project project, RuleFile draft) =>
        CompiledRuleSet.Create(FilesFor(project).Where(f => !string.Equals(f.Path, draft.Path, StringComparison.OrdinalIgnoreCase)).Append(draft));
}
