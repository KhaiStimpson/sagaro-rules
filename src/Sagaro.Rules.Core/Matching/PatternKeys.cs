using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Matching;

/// <summary>
/// The cheap, syntax-only names that index patterns and pre-filter candidates (design §12): a node meets only the
/// patterns filed under one of its keys, so unrelated code costs a dictionary lookup.
/// </summary>
internal static class PatternKeys
{
    private const string AttributeSuffix = "Attribute";

    /// <summary>
    /// The name an expression is "about": the called or accessed member, the created type, an identifier, or (as
    /// <c>#</c> + kind) a literal. Null for anything else, and for a placeholder when <paramref name="isPlaceholder"/> says so.
    /// </summary>
    public static string? NameOf(ExpressionSyntax expression, Func<IdentifierNameSyntax, bool>? isPlaceholder = null) => expression switch
    {
        ParenthesizedExpressionSyntax p => NameOf(p.Expression, isPlaceholder),
        InvocationExpressionSyntax inv => CompiledPattern.RightmostName(inv.Expression),
        MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax mb => mb.Name.Identifier.ValueText,
        ObjectCreationExpressionSyntax oc => CompiledPattern.RightmostTypeName(oc.Type),
        AwaitExpressionSyntax aw => NameOf(aw.Expression, isPlaceholder),
        ConditionalAccessExpressionSyntax ca => NameOf(ca.WhenNotNull, isPlaceholder),
        IdentifierNameSyntax id when isPlaceholder?.Invoke(id) == true => null,
        SimpleNameSyntax sn => sn.Identifier.ValueText,
        LiteralExpressionSyntax literal => "#" + literal.Kind(),
        _ => null,
    };

    /// <summary>A pattern operand's key name, preferring real names over literal kinds.</summary>
    public static string? PreferredName(Func<IdentifierNameSyntax, bool> isPlaceholder, params ExpressionSyntax[] operands)
    {
        List<string> names = [.. operands.Select(o => NameOf(o, isPlaceholder)).Where(n => n is not null).Select(n => n!)];
        return names.FirstOrDefault(n => !n.StartsWith("#", StringComparison.Ordinal)) ?? names.FirstOrDefault();
    }

    /// <summary><c>a &lt; b</c> and <c>b &gt; a</c> are the same comparison, so they share a family (and an index key).</summary>
    public static SyntaxKind Family(SyntaxKind kind) => kind switch
    {
        SyntaxKind.LessThanExpression => SyntaxKind.GreaterThanExpression,
        SyntaxKind.LessThanOrEqualExpression => SyntaxKind.GreaterThanOrEqualExpression,
        _ => kind,
    };

    /// <summary>The kind that means the same with the operands swapped (<c>&gt;</c> ↔ <c>&lt;</c>, <c>==</c> ↔ <c>==</c>), if any.</summary>
    public static SyntaxKind? Mirror(SyntaxKind kind) => kind switch
    {
        SyntaxKind.LessThanExpression => SyntaxKind.GreaterThanExpression,
        SyntaxKind.GreaterThanExpression => SyntaxKind.LessThanExpression,
        SyntaxKind.LessThanOrEqualExpression => SyntaxKind.GreaterThanOrEqualExpression,
        SyntaxKind.GreaterThanOrEqualExpression => SyntaxKind.LessThanOrEqualExpression,
        SyntaxKind.EqualsExpression => SyntaxKind.EqualsExpression,
        SyntaxKind.NotEqualsExpression => SyntaxKind.NotEqualsExpression,
        _ => null,
    };

    /// <summary><c>Obsolete</c> for <c>Obsolete</c>, <c>ObsoleteAttribute</c> and <c>System.Obsolete</c>.</summary>
    public static string AttributeKey(string name) =>
        name.Length > AttributeSuffix.Length && name.EndsWith(AttributeSuffix, StringComparison.Ordinal)
            ? name.Substring(0, name.Length - AttributeSuffix.Length)
            : name;

    public static string? AttributeKey(AttributeSyntax attribute) =>
        CompiledPattern.RightmostTypeName(attribute.Name) is { } name ? AttributeKey(name) : null;

    /// <summary>Index keys a candidate expression could match (syntax only; target-typed <c>new()</c> is resolved by the evaluator).</summary>
    public static IEnumerable<(PatternRootKind Kind, string Name)> ForExpression(ExpressionSyntax node)
    {
        switch (node)
        {
            case InvocationExpressionSyntax inv when CompiledPattern.RightmostName(inv.Expression) is { } n:
                yield return (PatternRootKind.Invocation, n);
                break;
            case ObjectCreationExpressionSyntax oc when CompiledPattern.RightmostTypeName(oc.Type) is { } t:
                yield return (PatternRootKind.ObjectCreation, t);
                break;
            case MemberAccessExpressionSyntax ma when ma.IsKind(SyntaxKind.SimpleMemberAccessExpression) && !IsInvoked(ma):
                yield return (PatternRootKind.MemberAccess, ma.Name.Identifier.ValueText);
                break;
            case IdentifierNameSyntax id when !IsInvoked(id) && !IsNameOfMemberAccess(id) && id.Parent is not QualifiedNameSyntax:
                yield return (PatternRootKind.MemberAccess, id.Identifier.ValueText); // e.g. Now under `using static System.DateTime`
                yield return (PatternRootKind.Identifier, id.Identifier.ValueText);
                break;
            case MemberBindingExpressionSyntax mb when !IsInvoked(mb):
                yield return (PatternRootKind.MemberAccess, mb.Name.Identifier.ValueText); // a?.B, for ban rules written a.B
                break;
            case ConditionalAccessExpressionSyntax ca when NameOf(ca.WhenNotNull) is { } n:
                yield return (PatternRootKind.ConditionalAccess, n);
                break;
            case AwaitExpressionSyntax aw when NameOf(aw.Expression) is { } n:
                yield return (PatternRootKind.Await, n);
                break;
            case BinaryExpressionSyntax binary:
                string family = Family(binary.Kind()) + ":";
                string? left = NameOf(binary.Left);
                string? right = NameOf(binary.Right);
                yield return (PatternRootKind.Binary, family);
                if (left is not null)
                {
                    yield return (PatternRootKind.Binary, family + left);
                }

                if (right is not null && right != left)
                {
                    yield return (PatternRootKind.Binary, family + right);
                }

                break;
            case PrefixUnaryExpressionSyntax prefix:
                foreach ((PatternRootKind, string) key in UnaryKeys(prefix.Kind(), prefix.Operand))
                {
                    yield return key;
                }

                break;
            case PostfixUnaryExpressionSyntax postfix:
                foreach ((PatternRootKind, string) key in UnaryKeys(postfix.Kind(), postfix.Operand))
                {
                    yield return key;
                }

                break;
            case LiteralExpressionSyntax literal:
                yield return (PatternRootKind.Literal, literal.Kind().ToString());
                break;
        }
    }

    /// <summary>Index keys a candidate statement could match.</summary>
    public static IEnumerable<(PatternRootKind Kind, string Name)> ForStatement(StatementSyntax statement)
    {
        if (statement is ExpressionStatementSyntax es)
        {
            yield return (PatternRootKind.Statement, ExpressionStatementKey(null));
            if (NameOf(es.Expression) is { } name)
            {
                yield return (PatternRootKind.Statement, ExpressionStatementKey(name));
            }

            yield break;
        }

        yield return (PatternRootKind.Statement, statement.Kind().ToString());
    }

    public static string ExpressionStatementKey(string? name) => nameof(SyntaxKind.ExpressionStatement) + ":" + name;

    public static string UnaryKey(SyntaxKind kind, string? name) => kind + ":" + name;

    private static IEnumerable<(PatternRootKind, string)> UnaryKeys(SyntaxKind kind, ExpressionSyntax operand)
    {
        yield return (PatternRootKind.Unary, UnaryKey(kind, null));
        if (NameOf(operand) is { } name)
        {
            yield return (PatternRootKind.Unary, UnaryKey(kind, name));
        }
    }

    private static bool IsInvoked(ExpressionSyntax e) => e.Parent is InvocationExpressionSyntax inv && inv.Expression == e;

    private static bool IsNameOfMemberAccess(IdentifierNameSyntax id) => id.Parent is MemberAccessExpressionSyntax ma && ma.Name == id;
}
