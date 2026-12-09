using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>A rule the codebase already implies. Accept it (write <see cref="Draft"/>) or dismiss it by <see cref="Id"/>.</summary>
public sealed class Suggestion(
    string id,
    SuggestionKind kind,
    string title,
    string explanation,
    SuggestionEvidence evidence,
    RuleDraft? draft,
    IReadOnlyList<NullabilityGap> nullabilityGaps)
{
    /// <summary>Stable fingerprint (kind + key facts, not counts), so a dismissal sticks while the code changes.</summary>
    public string Id { get; } = id;

    public SuggestionKind Kind { get; } = kind;

    /// <summary>The plain answer, e.g. <c>Use string.Empty instead of ""</c>.</summary>
    public string Title { get; } = title;

    /// <summary>One or two sentences: why, with the key numbers.</summary>
    public string Explanation { get; } = explanation;

    public SuggestionEvidence Evidence { get; } = evidence;

    /// <summary>The rule to write when the suggestion is accepted; null when the fix is a code change (nullability).</summary>
    public RuleDraft? Draft { get; } = draft;

    /// <summary>Attributes to copy onto a wrapper; empty unless <see cref="Kind"/> is <see cref="SuggestionKind.WrapperNullability"/>.</summary>
    public IReadOnlyList<NullabilityGap> NullabilityGaps { get; } = nullabilityGaps;
}
