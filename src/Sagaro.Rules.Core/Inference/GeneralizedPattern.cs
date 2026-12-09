using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Inference;

/// <summary>A selection turned into a <c>match</c> pattern by <see cref="SelectionGeneralizer"/>.</summary>
public sealed class GeneralizedPattern
{
    public GeneralizedPattern(string match, string display, ISymbol symbol)
    {
        Match = match;
        Display = display;
        Symbol = symbol;
    }

    /// <summary>E.g. <c>string.IsNullOrWhiteSpace($value:string$)</c>.</summary>
    public string Match { get; }

    /// <summary>Short text for menus and titles, e.g. <c>string.IsNullOrWhiteSpace(...)</c>.</summary>
    public string Display { get; }

    /// <summary>The method, constructor, property or field the selection refers to.</summary>
    public ISymbol Symbol { get; }
}
