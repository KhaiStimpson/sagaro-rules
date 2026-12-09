namespace Sagaro.Rules.Core.Inference;

/// <summary>The minimal before/after pair behind a review suggestion, ready for <see cref="RuleInference.Infer"/>.</summary>
public sealed class SuggestionPairResult
{
    private SuggestionPairResult(SuggestionPairStatus status, string before, string after, string? error)
    {
        Status = status;
        Before = before;
        After = after;
        Error = error;
    }

    public SuggestionPairStatus Status { get; }

    /// <summary>The smallest expression or statement(s) of the original code that the suggestion changes.</summary>
    public string Before { get; }

    /// <summary>What the suggestion puts in its place.</summary>
    public string After { get; }

    public string? Error { get; }

    internal static SuggestionPairResult Success(string before, string after) => new(SuggestionPairStatus.Success, before, after, null);

    internal static SuggestionPairResult NoChange() => new(SuggestionPairStatus.NoChange, "", "", "The suggestion doesn't change the code.");

    internal static SuggestionPairResult Invalid(string error) => new(SuggestionPairStatus.Invalid, "", "", error);
}
