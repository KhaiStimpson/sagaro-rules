namespace Sagaro.Rules.Core.Inference;

public enum SuggestionPairStatus
{
    Success,

    /// <summary>The suggestion is the same code as the lines it replaces.</summary>
    NoChange,

    /// <summary>The line range is outside the file, or the change isn't inside code that can become a rule.</summary>
    Invalid,
}
