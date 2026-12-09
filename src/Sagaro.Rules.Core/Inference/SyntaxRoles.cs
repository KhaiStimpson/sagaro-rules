using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Inference;

/// <summary>What role an expression plays, which decides whether it can become a placeholder.</summary>
internal static class SyntaxRoles
{
    /// <summary>
    /// A value a placeholder can stand for: not a literal or constant (those stay literal), not a type or
    /// namespace, and not a name that only makes sense where it is (a member name, a method group, a named argument).
    /// </summary>
    public static bool IsValue(ExpressionSyntax node, SemanticModel? model, CancellationToken cancellationToken)
    {
        if (node is LiteralExpressionSyntax or ThisExpressionSyntax or BaseExpressionSyntax or PredefinedTypeSyntax
            or DeclarationExpressionSyntax or OmittedArraySizeExpressionSyntax or InitializerExpressionSyntax
            || IsNamePart(node)
            || node.Parent is InvocationExpressionSyntax invocation && invocation.Expression == node
            || node.Parent is NameColonSyntax or NameEqualsSyntax or ExpressionColonSyntax
            || node.Parent is AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax } assignment && assignment.Left == node
            || node is TypeSyntax && SyntaxFacts.IsInTypeOnlyContext(node))
        {
            return false;
        }

        if (model is null)
        {
            return !LooksLikeStaticAccess(node);
        }

        return model.GetSymbolInfo(node, cancellationToken).Symbol is not INamespaceOrTypeSymbol
            && !model.GetConstantValue(node, cancellationToken).HasValue;
    }

    /// <summary>The <c>B</c> in <c>a.B</c>, <c>?.B</c> or <c>A.B</c> (a type name): only meaningful together with what's on its left.</summary>
    public static bool IsNamePart(ExpressionSyntax node) =>
        node.Parent is MemberAccessExpressionSyntax ma && ma.Name == node
        || node.Parent is MemberBindingExpressionSyntax
        || node.Parent is QualifiedNameSyntax q && q.Right == node
        || node.Parent is AliasQualifiedNameSyntax;

    /// <summary>
    /// Without a semantic model, <c>Console</c> in <c>Console.WriteLine</c> and <c>StringComparison.Ordinal</c>
    /// are guessed to be types or static members (an upper-case name on the left of a dot) and stay literal.
    /// </summary>
    private static bool LooksLikeStaticAccess(ExpressionSyntax node)
    {
        if (node is IdentifierNameSyntax id && node.Parent is MemberAccessExpressionSyntax parent && parent.Expression == node)
        {
            return StartsUpper(id);
        }

        if (node is not MemberAccessExpressionSyntax)
        {
            return false;
        }

        ExpressionSyntax left = node;
        while (left is MemberAccessExpressionSyntax ma)
        {
            left = ma.Expression;
        }

        return left is IdentifierNameSyntax leftmost && StartsUpper(leftmost);
    }

    private static bool StartsUpper(IdentifierNameSyntax id) => id.Identifier.ValueText.Length > 0 && char.IsUpper(id.Identifier.ValueText[0]);
}
