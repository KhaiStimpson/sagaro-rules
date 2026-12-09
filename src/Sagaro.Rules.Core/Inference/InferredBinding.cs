using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Inference;

/// <summary>One placeholder of an inferred rule and the code it stands for, so a UI can highlight it on both sides.</summary>
public sealed class InferredBinding
{
    public InferredBinding(string placeholder, string? type, string code, IReadOnlyList<TextSpan> beforeSpans, IReadOnlyList<TextSpan> afterSpans)
    {
        Placeholder = placeholder;
        Type = type;
        Code = code;
        BeforeSpans = beforeSpans;
        AfterSpans = afterSpans;
    }

    /// <summary>The placeholder's name, without <c>$</c> (e.g. <c>value</c>).</summary>
    public string Placeholder { get; }

    /// <summary>The type constraint in <c>match</c>, if any (e.g. <c>string</c>).</summary>
    public string? Type { get; }

    /// <summary>The code in the before snippet that the placeholder replaced (e.g. <c>customer.Name</c>).</summary>
    public string Code { get; }

    /// <summary>Where that code is in the before snippet (offsets into the string passed in).</summary>
    public IReadOnlyList<TextSpan> BeforeSpans { get; }

    /// <summary>Where that code is in the after snippet.</summary>
    public IReadOnlyList<TextSpan> AfterSpans { get; }
}
