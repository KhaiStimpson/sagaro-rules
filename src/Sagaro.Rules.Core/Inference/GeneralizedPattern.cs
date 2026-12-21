using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Inference;

/// <summary>A selection turned into a <c>match</c> pattern by <see cref="SelectionGeneralizer"/>.</summary>
public sealed class GeneralizedPattern(string match, string display, ISymbol symbol)
{
    /// <summary>E.g. <c>string.IsNullOrWhiteSpace($value:string$)</c>.</summary>
    public string Match { get; } = match;

    /// <summary>Short text for menus and titles, e.g. <c>string.IsNullOrWhiteSpace(...)</c>.</summary>
    public string Display { get; } = display;

    /// <summary>The method, constructor, property or field the selection refers to.</summary>
    public ISymbol Symbol { get; } = symbol;
}
