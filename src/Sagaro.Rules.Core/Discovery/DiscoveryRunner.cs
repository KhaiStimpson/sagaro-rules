using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Evaluation;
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
        DiscoveryOptions merged = CopyOf(options);
        foreach (Project project in solution.Projects.Where(p => p.Language == LanguageNames.CSharp))
        {
            if (await DiscoveryProject.FromProjectAsync(project, cancellationToken).ConfigureAwait(false) is { } discovered)
            {
                projects.Add(discovered);
            }

            List<RuleFile> ruleFiles = [];
            foreach (TextDocument document in project.AdditionalDocuments)
            {
                if (document.FilePath is not { } path)
                {
                    continue;
                }

                if (RuleLoader.IsRuleFile(path))
                {
                    ruleFiles.Add(new RuleFile(path, await TextOfAsync(document, cancellationToken).ConfigureAwait(false)));
                }
                else if (DismissalFile.IsDismissalFile(path))
                {
                    merged.DismissedIds.UnionWith(DismissalFile.Parse(await TextOfAsync(document, cancellationToken).ConfigureAwait(false)).Select(d => d.Id));
                }
            }

            merged.AddExistingRules(CompiledRuleSetCache.GetOrCreate(ruleFiles));
        }

        return Run(projects, merged, cancellationToken);
    }

    private static List<Suggestion> Run(List<DiscoveryProject> projects, DiscoveryOptions options, CancellationToken cancellationToken)
    {
        List<DiscoveryProject> ordered = projects.OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        IEnumerable<Suggestion> all = UnusedWrapperDiscovery.Find(ordered, options, cancellationToken)
            .Concat(InconsistencyDiscovery.Find(ordered, options, cancellationToken))
            .Concat(LayerLeakDiscovery.Find(ordered, options, cancellationToken));

        return all
            .Where(s => !options.DismissedIds.Contains(s.Id))
            .Where(s => !IsCoveredLayerLeak(s, options))
            .GroupBy(s => s.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .OrderBy(s => s.Kind)
            .ThenByDescending(s => s.Evidence.Count)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
    }

    private static async Task<string> TextOfAsync(TextDocument document, CancellationToken cancellationToken) =>
        (await document.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();

    private static DiscoveryOptions CopyOf(DiscoveryOptions options)
    {
        DiscoveryOptions copy = new()
        {
            InconsistencyMajority = options.InconsistencyMajority,
            InconsistencyMinimumOccurrences = options.InconsistencyMinimumOccurrences,
            LayerLeakMaxFiles = options.LayerLeakMaxFiles,
            LayerLeakMaxFileShare = options.LayerLeakMaxFileShare,
            MaxEvidenceLocations = options.MaxEvidenceLocations,
        };
        Copy(options.CoreLayerSuffixes, copy.CoreLayerSuffixes);
        Copy(options.InfrastructureNamespaces, copy.InfrastructureNamespaces);
        Copy(options.SiblingIgnoredNamespaces, copy.SiblingIgnoredNamespaces);
        Copy(options.ExistingRules, copy.ExistingRules);
        copy.DismissedIds.UnionWith(options.DismissedIds);
        return copy;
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
