using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Discovery;

/// <summary>
/// Whole-solution discovery for the CLI and serve: every rule file the projects load counts as an existing rule
/// (whether or not the projects reference the package), and <c>.sagaro/dismissed.yaml</c> at the root is honoured.
/// </summary>
internal static class DiscoveryService
{
    public static async Task<IReadOnlyList<Suggestion>> RunAsync(LoadedWorkspace workspace, Solution solution, bool includeDismissed, CancellationToken cancellationToken)
    {
        DiscoveryOptions options = new();
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (Project project in workspace.ProjectsIn(solution))
        {
            foreach (RuleFile file in ProjectRules.FilesFor(project))
            {
                if (seen.Add(file.Path) && RuleParser.Parse(file.Path, file.Text).Rule is { Enabled: true } rule)
                {
                    options.ExistingRules.Add(rule);
                }
            }
        }

        if (!includeDismissed)
        {
            options.DismissedIds.UnionWith(Dismissed(workspace.Root));
        }

        return await DiscoveryRunner.RunAsync(workspace.WithoutAnalyzerProjects(solution), options, cancellationToken).ConfigureAwait(false);
    }

    public static IReadOnlySet<string> Dismissed(string root) =>
        new HashSet<string>(DismissalFile.ReadFromRepo(root).Select(d => d.Id), StringComparer.Ordinal);

    /// <summary>Adds (or replaces) an entry in <c>&lt;root&gt;/.sagaro/dismissed.yaml</c>; returns the file's path.</summary>
    /// <summary><c>&lt;root&gt;/.sagaro/dismissed.yaml</c>.</summary>
    public static string DismissalPath(string root) => Path.Combine(root, ".sagaro", "dismissed.yaml");

    public static string Dismiss(string root, Suggestion suggestion, string? reason)
    {
        string path = DismissalPath(root);
        string? existing = File.Exists(path) ? File.ReadAllText(path) : null;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, DismissalFile.Dismiss(existing, DismissedSuggestion.From(suggestion, Environment.UserName, reason)));
        return path;
    }

    /// <summary>The project that holds the suggestion's first piece of evidence (where a project rule for it goes).</summary>
    public static Project? ProjectOf(LoadedWorkspace workspace, Solution solution, Suggestion suggestion)
    {
        foreach (SuggestionLocation location in suggestion.Evidence.Locations)
        {
            Project? project = workspace.ProjectsIn(solution).FirstOrDefault(p => p.Documents.Any(d => string.Equals(d.FilePath, location.FilePath, StringComparison.OrdinalIgnoreCase)));
            if (project is not null)
            {
                return project;
            }
        }

        return null;
    }
}
