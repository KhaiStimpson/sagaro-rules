using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Inference;

/// <summary>
/// The same code appears more than once in the before snippet, so it isn't clear whether every occurrence
/// must be that code. The inferred rule assumes they must (the first alternative); the others let one
/// occurrence carry the placeholder and the rest match any expression.
/// </summary>
public sealed class InferenceAmbiguity
{
    public InferenceAmbiguity(string placeholder, string code, IReadOnlyList<TextSpan> beforeSpans, IReadOnlyList<InferenceAlternative> alternatives)
    {
        Placeholder = placeholder;
        Code = code;
        BeforeSpans = beforeSpans;
        Alternatives = alternatives;
    }

    public string Placeholder { get; }

    public string Code { get; }

    public IReadOnlyList<TextSpan> BeforeSpans { get; }

    public IReadOnlyList<InferenceAlternative> Alternatives { get; }
}
