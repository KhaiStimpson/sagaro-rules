using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Matching;

/// <summary>A successful match: what each placeholder bound to.</summary>
public sealed class MatchResult
{
    public MatchResult(IReadOnlyDictionary<string, ExpressionSyntax> bindings)
    {
        Bindings = bindings;
    }

    /// <summary>Placeholder name (without prefix, e.g. <c>value</c>) → bound code.</summary>
    public IReadOnlyDictionary<string, ExpressionSyntax> Bindings { get; }
}
