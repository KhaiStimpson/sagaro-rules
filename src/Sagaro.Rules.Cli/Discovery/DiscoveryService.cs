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
            foreach (RuleFile file in workspace.Rules.FilesFor(project))
            {
                if (seen.Add(file.Path) && RuleParser.Parse(file.Path, file.Text).Rule is { Enabled: true } rule)
                {
                    options.ExistingRules.Add(rule);
                }
            }
        }

        if (!includeDismissed)
        {
            options.DismissedIds.UnionWith(Dismissed(workspace));
        }

        return await DiscoveryRunner.RunAsync(workspace.WithoutAnalyzerProjects(solution), options, cancellationToken);
    }

    /// <summary>The dismissed ids in the repo's <c>.sagaro/dismissed.yaml</c> and the store's <c>repos/&lt;key&gt;/dismissed.yaml</c>.</summary>
    public static IReadOnlySet<string> Dismissed(LoadedWorkspace workspace)
    {
        HashSet<string> ids = new(DismissalFile.ReadFromRepo(workspace.Root).Select(d => d.Id), StringComparer.Ordinal);
        if (workspace.Rules.StoreDismissedFile is { } store && File.Exists(store))
        {
            ids.UnionWith(DismissalFile.Parse(File.ReadAllText(store)).Select(d => d.Id));
        }

        return ids;
    }

    /// <summary><c>&lt;root&gt;/.sagaro/dismissed.yaml</c>.</summary>
    public static string DismissalPath(string root) => Path.Combine(root, ".sagaro", "dismissed.yaml");

    /// <summary>
    /// Adds (or replaces) an entry in the repo's <c>.sagaro/dismissed.yaml</c>, or with <paramref name="inStore"/> in the
    /// store's <c>dismissed.yaml</c> for this repo; returns the file's path.
    /// </summary>
    public static string Dismiss(LoadedWorkspace workspace, Suggestion suggestion, string? reason, bool inStore)
    {
        string path = inStore
            ? workspace.Rules.StoreDismissedFile ?? throw new InvalidOperationException("The user store is switched off.")
            : DismissalPath(workspace.Root);
        string? existing = File.Exists(path) ? File.ReadAllText(path) : null;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, DismissalFile.Dismiss(existing, DismissedSuggestion.From(suggestion, Environment.UserName, reason)));
        if (inStore)
        {
            workspace.Rules.Store!.Remember(workspace.Rules.Repo!);
        }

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
