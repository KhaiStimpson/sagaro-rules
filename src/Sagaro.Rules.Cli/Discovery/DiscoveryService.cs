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

        return await DiscoveryRunner.RunAsync(workspace.WithoutAnalyzerProjects(solution), options, cancellationToken).ConfigureAwait(false);
    }

    public static IReadOnlySet<string> Dismissed(string root) =>
        new HashSet<string>(DismissalFile.ReadFromRepo(root).Select(d => d.Id), StringComparer.Ordinal);

    /// <summary>The dismissed ids in the repo's <c>.sagaro/dismissed.yaml</c> and the store's <c>repos/&lt;key&gt;/dismissed.yaml</c>.</summary>
    public static IReadOnlySet<string> Dismissed(LoadedWorkspace workspace)
    {
        HashSet<string> ids = new(Dismissed(workspace.Root), StringComparer.Ordinal);
        if (workspace.Rules.StoreDismissedFile is { } store && File.Exists(store))
        {
            ids.UnionWith(DismissalFile.Parse(File.ReadAllText(store)).Select(d => d.Id));
        }

        return ids;
    }

    /// <summary><c>&lt;root&gt;/.sagaro/dismissed.yaml</c>.</summary>
    public static string DismissalPath(string root) => Path.Combine(root, ".sagaro", "dismissed.yaml");

    /// <summary>Adds (or replaces) an entry in the store's <c>dismissed.yaml</c> for this repo; returns the file's path.</summary>
    public static string DismissInStore(LoadedWorkspace workspace, Suggestion suggestion, string? reason)
    {
        string path = workspace.Rules.StoreDismissedFile ?? throw new InvalidOperationException("The user store is switched off.");
        string? existing = File.Exists(path) ? File.ReadAllText(path) : null;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, DismissalFile.Dismiss(existing, DismissedSuggestion.From(suggestion, Environment.UserName, reason)));
        workspace.Rules.Store!.Remember(workspace.Rules.Repo!);
        return path;
    }

    /// <summary>Adds (or replaces) an entry in <c>&lt;root&gt;/.sagaro/dismissed.yaml</c>; returns the file's path.</summary>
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
