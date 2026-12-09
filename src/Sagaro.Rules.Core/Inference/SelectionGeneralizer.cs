using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Inference;

/// <summary>
/// Selection → pattern (design 8.1): arguments become typed placeholders named after the parameters,
/// and the type is fully qualified so the pattern works from any file.
/// </summary>
public static class SelectionGeneralizer
{
    /// <summary>
    /// The pattern for a selected call, member access or <c>new</c> (or an expression statement of one, which gives a
    /// statement pattern); null when the node doesn't bind to a method, constructor, property or field.
    /// </summary>
    public static GeneralizedPattern? Generalize(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        ExpressionSyntax? expression = node switch
        {
            ExpressionStatementSyntax statement => statement.Expression,
            ExpressionSyntax e => e,
            _ => null,
        };
        if (expression is null || model.GetSymbolInfo(expression, cancellationToken).Symbol is not { } symbol)
        {
            return null;
        }

        (string? match, string display) = Generalize(symbol);
        if (match is null)
        {
            return null;
        }

        return new GeneralizedPattern(node is ExpressionStatementSyntax ? match + ";" : match, display, symbol);
    }

    private static (string? Match, string Display) Generalize(ISymbol symbol)
    {
        switch (symbol)
        {
            case IMethodSymbol { MethodKind: MethodKind.Constructor } ctor:
                return ($"new {TypeNames.Of(ctor.ContainingType)}({Placeholders(ctor)})", $"new {ctor.ContainingType.Name}(...)");

            case IMethodSymbol m:
                IMethodSymbol original = m.ReducedFrom ?? m;
                if (original.IsStatic && !original.IsExtensionMethod)
                {
                    return ($"{TypeNames.Of(m.ContainingType)}.{m.Name}({Placeholders(m)})", $"{TypeNames.Of(m.ContainingType)}.{m.Name}(...)");
                }

                ITypeSymbol receiverType = m.ReducedFrom is not null ? m.ReceiverType! : m.ContainingType;
                return ($"$target:{TypeNames.Of(receiverType)}$.{m.Name}({Placeholders(m)})", $"{receiverType.Name}.{m.Name}(...)");

            case IPropertySymbol or IFieldSymbol when symbol.IsStatic:
                return ($"{TypeNames.Of(symbol.ContainingType)}.{symbol.Name}", $"{TypeNames.Of(symbol.ContainingType)}.{symbol.Name}");

            case IPropertySymbol or IFieldSymbol:
                return ($"$target:{TypeNames.Of(symbol.ContainingType)}$.{symbol.Name}", $"{symbol.ContainingType.Name}.{symbol.Name}");
        }

        return (null, symbol.Name);
    }

    private static string Placeholders(IMethodSymbol method) =>
        string.Join(", ", method.Parameters.Select(p => $"${p.Name}:{TypeNames.Of(p.Type)}$"));
}
