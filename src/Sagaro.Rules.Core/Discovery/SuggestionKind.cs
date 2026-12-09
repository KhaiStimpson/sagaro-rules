namespace Sagaro.Rules.Core.Discovery;

/// <summary>Which discovery heuristic found a suggestion.</summary>
public enum SuggestionKind
{
    /// <summary>A wrapper exists, but call sites still call the API it wraps.</summary>
    UnusedWrapper,

    /// <summary>A wrapper lacks the wrapped API's nullable-flow attributes.</summary>
    WrapperNullability,

    /// <summary>Two interchangeable forms, one clearly dominant (<c>string.Empty</c> vs <c>""</c>).</summary>
    Inconsistency,

    /// <summary>A core-layer project uses an infrastructure namespace in only a few files.</summary>
    LayerLeak,
}
