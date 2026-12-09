using System.Globalization;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Inference;

/// <summary>Review suggestions that all normalize to the same rule.</summary>
public sealed class SuggestionCluster
{
    public SuggestionCluster(string canonicalMatch, string canonicalReplace, RuleDraft draft, IReadOnlyList<ReviewSuggestion> suggestions)
    {
        CanonicalMatch = canonicalMatch;
        CanonicalReplace = canonicalReplace;
        Draft = draft;
        Suggestions = suggestions;
        Reviewers = [.. suggestions.Select(s => s.Reviewer).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(r => r, StringComparer.OrdinalIgnoreCase)];
    }

    public string CanonicalMatch { get; }

    public string CanonicalReplace { get; }

    /// <summary>The rule, as inferred from the first suggestion in the cluster.</summary>
    public RuleDraft Draft { get; }

    public IReadOnlyList<ReviewSuggestion> Suggestions { get; }

    public int Count => Suggestions.Count;

    /// <summary>Distinct reviewer logins (case-insensitive), sorted.</summary>
    public IReadOnlyList<string> Reviewers { get; }

    /// <summary>E.g. "Suggested 7 times by 3 reviewers".</summary>
    public string Summary => string.Format(
        CultureInfo.InvariantCulture,
        "Suggested {0} {1} by {2} {3}",
        Count,
        Count == 1 ? "time" : "times",
        Reviewers.Count,
        Reviewers.Count == 1 ? "reviewer" : "reviewers");
}
