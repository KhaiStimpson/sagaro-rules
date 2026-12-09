using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Matching;

/// <summary>
/// A rule's <c>match</c> pattern parsed as real C#. Placeholders like <c>$value:string$</c>
/// become identifiers (<c>__sr_value</c>) so the pattern is an ordinary expression tree.
/// </summary>
public sealed class CompiledPattern
{
    public const string PlaceholderPrefix = "__sr_";

    /// <summary>Matches <c>$name$</c> and <c>$name:Type$</c>; group 1 is the name, group 2 the type.</summary>
    public static readonly Regex PlaceholderRegex = new(@"\$([A-Za-z_][A-Za-z0-9_]*)(?::([^$]+))?\$", RegexOptions.Compiled);

    private CompiledPattern(Rule rule, ExpressionSyntax root, IReadOnlyDictionary<string, Placeholder> placeholders, PatternRootKind kind, string keyName)
    {
        Rule = rule;
        Root = root;
        Placeholders = placeholders;
        Kind = kind;
        KeyName = keyName;
    }

    public Rule Rule { get; }

    public ExpressionSyntax Root { get; }

    /// <summary>Keyed by the identifier used in <see cref="Root"/> (e.g. <c>__sr_value</c>).</summary>
    public IReadOnlyDictionary<string, Placeholder> Placeholders { get; }

    public PatternRootKind Kind { get; }

    /// <summary>Simple name used to pre-filter candidates (method / member / type name).</summary>
    public string KeyName { get; }

    public bool IsPlaceholder(IdentifierNameSyntax id) => Placeholders.ContainsKey(id.Identifier.ValueText);

    public static PatternCompileResult Compile(Rule rule)
    {
        Dictionary<string, Placeholder> placeholders = [];
        string code = PlaceholderRegex.Replace(rule.Match, m =>
        {
            string name = m.Groups[1].Value;
            string id = PlaceholderPrefix + name;
            string? type = m.Groups[2].Success ? m.Groups[2].Value.Trim() : null;
            if (!placeholders.TryGetValue(id, out Placeholder? existing) || existing.Type is null)
            {
                placeholders[id] = new Placeholder(name, type);
            }

            return id;
        });

        ExpressionSyntax root = SyntaxFactory.ParseExpression(code);
        if (root.ContainsDiagnostics)
        {
            return PatternCompileResult.Failure($"'match' is not a valid C# expression: {root.GetDiagnostics().First().GetMessage(CultureInfo.InvariantCulture)}");
        }

        while (root is ParenthesizedExpressionSyntax p)
        {
            root = p.Expression;
        }

        return root switch
        {
            InvocationExpressionSyntax inv when RightmostName(inv.Expression) is { } n =>
                PatternCompileResult.Success(new CompiledPattern(rule, root, placeholders, PatternRootKind.Invocation, n)),
            MemberAccessExpressionSyntax ma =>
                PatternCompileResult.Success(new CompiledPattern(rule, root, placeholders, PatternRootKind.MemberAccess, ma.Name.Identifier.ValueText)),
            ObjectCreationExpressionSyntax oc when RightmostTypeName(oc.Type) is { } t =>
                PatternCompileResult.Success(new CompiledPattern(rule, root, placeholders, PatternRootKind.ObjectCreation, t)),
            IdentifierNameSyntax id when !placeholders.ContainsKey(id.Identifier.ValueText) =>
                PatternCompileResult.Success(new CompiledPattern(rule, root, placeholders, PatternRootKind.Identifier, id.Identifier.ValueText)),
            _ => PatternCompileResult.Failure("'match' must be a method call, member access, 'new' expression or name (statement patterns are not supported yet)"),
        };
    }

    /// <summary>The method or member name an expression ends in (<c>a.B</c> → <c>B</c>), if any.</summary>
    public static string? RightmostName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
        SimpleNameSyntax sn => sn.Identifier.ValueText,
        MemberBindingExpressionSyntax mb => mb.Name.Identifier.ValueText,
        _ => null,
    };

    /// <summary>The simple name of a type (<c>System.Net.Http.HttpClient</c> → <c>HttpClient</c>), if any.</summary>
    public static string? RightmostTypeName(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax q => q.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
        SimpleNameSyntax s => s.Identifier.ValueText,
        _ => null,
    };
}
