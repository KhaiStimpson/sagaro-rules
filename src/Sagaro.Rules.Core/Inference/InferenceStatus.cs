namespace Sagaro.Rules.Core.Inference;

public enum InferenceStatus
{
    /// <summary>A rule was inferred; see <see cref="InferenceResult.Draft"/>.</summary>
    Success,

    /// <summary>Before and after are the same code, so there is no rule to infer.</summary>
    NoChange,

    /// <summary>The input can't become a rule (it doesn't parse, or before and after are different kinds of code).</summary>
    Invalid,
}
