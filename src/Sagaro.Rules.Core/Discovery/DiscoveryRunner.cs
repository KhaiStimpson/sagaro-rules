using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>
/// Whole-solution discovery ("rules you didn't know you had"), for the CLI's <c>discover</c> command and the IDE
/// extensions. Deterministic: the same code gives the same suggestions, in the same order, with the same ids.
/// </summary>
public static class DiscoveryRunner
{
    /// <summary>
    /// Runs every heuristic over a workspace solution (C# projects only). Rule files and <c>.sagaro/dismissed.yaml</c>
    /// found among the projects' AdditionalFiles are honoured on top of <paramref name="options"/>.
    /// </summary>
    public static async Task<IReadOnlyList<Suggestion>> RunAsync(Solution solution, DiscoveryOptions options, CancellationToken cancellationToken)
    {
        List<DiscoveryProject> projects = [];
        Dictionary<string, string> additional = new(StringComparer.OrdinalIgnoreCase);
        foreach (Project project in solution.Projects.Where(p => p.Language == LanguageNames.CSharp))
        {
            if (await DiscoveryProject.FromProjectAsync(project, cancellationToken).ConfigureAwait(false) is { } discovered)
            {
                projects.Add(discovered);
            }

            foreach (TextDocument document in project.AdditionalDocuments)
            {
                if (document.FilePath is { } path && !additional.ContainsKey(path) && (RuleLoader.IsRuleFile(path) || DismissalFile.IsDismissalFile(path)))
                {
                    additional[path] = (await document.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();
                }
            }
        }

        DiscoveryOptions merged = WithFiles(options, additional);
        return await RunAsync(projects, merged, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs every heuristic over already-compiled projects.</summary>
    public static Task<IReadOnlyList<Suggestion>> RunAsync(IReadOnlyList<DiscoveryProject> projects, DiscoveryOptions options, CancellationToken cancellationToken)
    {
        List<DiscoveryProject> ordered = projects.OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        IEnumerable<Suggestion> all = UnusedWrapperDiscovery.Find(ordered, options, cancellationToken)
            .Concat(InconsistencyDiscovery.Find(ordered, options, cancellationToken))
            .Concat(LayerLeakDiscovery.Find(ordered, options, cancellationToken));

        IReadOnlyList<Suggestion> result = all
            .Where(s => !options.DismissedIds.Contains(s.Id))
            .Where(s => !IsCoveredLayerLeak(s, options))
            .GroupBy(s => s.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .OrderBy(s => s.Kind)
            .ThenByDescending(s => s.Evidence.Count)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(result);
    }

    private static DiscoveryOptions WithFiles(DiscoveryOptions options, Dictionary<string, string> files)
    {
        DiscoveryOptions merged = new()
        {
            InconsistencyMajority = options.InconsistencyMajority,
            InconsistencyMinimumOccurrences = options.InconsistencyMinimumOccurrences,
            LayerLeakMaxFiles = options.LayerLeakMaxFiles,
            LayerLeakMaxFileShare = options.LayerLeakMaxFileShare,
            MaxEvidenceLocations = options.MaxEvidenceLocations,
        };
        Copy(options.CoreLayerSuffixes, merged.CoreLayerSuffixes);
        Copy(options.InfrastructureNamespaces, merged.InfrastructureNamespaces);
        Copy(options.SiblingIgnoredNamespaces, merged.SiblingIgnoredNamespaces);
        Copy(options.ExistingRules, merged.ExistingRules);
        merged.DismissedIds.UnionWith(options.DismissedIds);

        foreach (KeyValuePair<string, string> file in files.OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (DismissalFile.IsDismissalFile(file.Key))
            {
                merged.DismissedIds.UnionWith(DismissalFile.Parse(file.Value).Select(d => d.Id));
            }
            else if (RuleParser.Parse(file.Key, file.Value).Rule is { Enabled: true } rule)
            {
                merged.ExistingRules.Add(rule);
            }
        }

        return merged;
    }

    private static void Copy<T>(IEnumerable<T> from, ICollection<T> to)
    {
        to.Clear();
        foreach (T item in from)
        {
            to.Add(item);
        }
    }

    private static bool IsCoveredLayerLeak(Suggestion suggestion, DiscoveryOptions options) =>
        suggestion.Kind == SuggestionKind.LayerLeak
        && suggestion.Draft is { } draft
        && draft.ForbidNamespaces.All(ns => draft.ScopeProjects.All(project => SuggestionCoverage.HasForbidRule(options.ExistingRules, project, ns)));
}
