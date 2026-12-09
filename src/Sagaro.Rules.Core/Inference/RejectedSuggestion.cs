namespace Sagaro.Rules.Core.Inference;

/// <summary>A review suggestion that couldn't become a rule, and why.</summary>
public sealed class RejectedSuggestion
{
    public RejectedSuggestion(ReviewSuggestion suggestion, string reason)
    {
        Suggestion = suggestion;
        Reason = reason;
    }

    public ReviewSuggestion Suggestion { get; }

    public string Reason { get; }
}
