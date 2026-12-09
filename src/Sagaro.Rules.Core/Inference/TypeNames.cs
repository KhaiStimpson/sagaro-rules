using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Inference;

internal static class TypeNames
{
    /// <summary>Fully qualified, keywords for special types (<c>string</c>, <c>int</c>), no <c>?</c> on reference types.</summary>
    private static readonly SymbolDisplayFormat Format = SymbolDisplayFormat.CSharpErrorMessageFormat
        .WithMiscellaneousOptions(SymbolDisplayFormat.CSharpErrorMessageFormat.MiscellaneousOptions & ~SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public static string Of(ITypeSymbol type) => type.ToDisplayString(Format);
}
