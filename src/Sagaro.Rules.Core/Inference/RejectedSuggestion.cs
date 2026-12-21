namespace Sagaro.Rules.Core.Inference;

/// <summary>A review suggestion that couldn't become a rule, and why.</summary>
public sealed class RejectedSuggestion(ReviewSuggestion suggestion, string reason)
{
    public ReviewSuggestion Suggestion { get; } = suggestion;

    public string Reason { get; } = reason;
}
