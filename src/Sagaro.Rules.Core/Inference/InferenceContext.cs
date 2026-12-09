using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Inference;

/// <summary>
/// Where the snippets come from: they are bound as if written at <see cref="Position"/> (inside a method body)
/// of the document behind <see cref="Model"/>. That lets inference name placeholders after parameters, add type
/// constraints, fully qualify types in <c>match</c> and work out the <c>usings</c> the replacement needs.
/// </summary>
public sealed class InferenceContext
{
    public InferenceContext(SemanticModel model, int position)
    {
        Model = model;
        Position = position;
    }

    public SemanticModel Model { get; }

    public int Position { get; }
}
