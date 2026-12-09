using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Matching;

/// <summary>Places where C# needs a compile-time constant, so <c>""</c> can't become <c>string.Empty</c> there.</summary>
internal static class ConstantContexts
{
    /// <summary>
    /// True inside attribute arguments, const initializers, case labels and patterns, default parameter values and
    /// enum member values.
    /// </summary>
    public static bool RequiresConstant(SyntaxNode node)
    {
        for (SyntaxNode? n = node.Parent; n is not null; n = n.Parent)
        {
            switch (n)
            {
                case AttributeArgumentSyntax:
                case CaseSwitchLabelSyntax:
                case ConstantPatternSyntax:
                case ParameterSyntax:
                case EnumMemberDeclarationSyntax:
                    return true;
                case FieldDeclarationSyntax field:
                    return field.Modifiers.Any(SyntaxKind.ConstKeyword);
                case LocalDeclarationStatementSyntax local:
                    return local.IsConst;
                case StatementSyntax:
                case MemberDeclarationSyntax:
                    return false;
            }
        }

        return false;
    }
}
