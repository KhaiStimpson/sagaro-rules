using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Sagaro.Rules.Engine.Rules;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Engine.Matching;

internal enum PatternRootKind { Invocation, MemberAccess, ObjectCreation, Identifier }

internal sealed class Placeholder
{
    public Placeholder(string name, string? type) { Name = name; Type = type; }
    public string Name { get; }
    public string? Type { get; }
}

/// <summary>
/// A rule's <c>match</c> pattern parsed as real C#. Placeholders like <c>$value:string$</c>
/// become identifiers (<c>__hr_value</c>) so the pattern is an ordinary expression tree.
/// </summary>
internal sealed class CompiledPattern
{
    internal const string PlaceholderPrefix = "__hr_";
    internal static readonly Regex PlaceholderRegex = new(@"\$([A-Za-z_][A-Za-z0-9_]*)(?::([^$]+))?\$", RegexOptions.Compiled);

    private CompiledPattern(Rule rule, ExpressionSyntax root, Dictionary<string, Placeholder> placeholders, PatternRootKind kind, string keyName)
    {
        Rule = rule;
        Root = root;
        Placeholders = placeholders;
        Kind = kind;
        KeyName = keyName;
    }

    public Rule Rule { get; }
    public ExpressionSyntax Root { get; }

    /// <summary>Keyed by the identifier used in <see cref="Root"/> (e.g. <c>__hr_value</c>).</summary>
    public Dictionary<string, Placeholder> Placeholders { get; }

    public PatternRootKind Kind { get; }

    /// <summary>Simple name used to pre-filter candidates (method / member / type name).</summary>
    public string KeyName { get; }

    public bool IsPlaceholder(IdentifierNameSyntax id) => Placeholders.ContainsKey(id.Identifier.ValueText);

    public static CompiledPattern? Compile(Rule rule, List<string> errors)
    {
        var placeholders = new Dictionary<string, Placeholder>();
        var code = PlaceholderRegex.Replace(rule.Match, m =>
        {
            var name = m.Groups[1].Value;
            var id = PlaceholderPrefix + name;
            var type = m.Groups[2].Success ? m.Groups[2].Value.Trim() : null;
            if (!placeholders.TryGetValue(id, out var existing) || existing.Type is null)
                placeholders[id] = new Placeholder(name, type);
            return id;
        });

        var root = SyntaxFactory.ParseExpression(code);
        if (root.ContainsDiagnostics)
        {
            errors.Add($"'match' is not a valid C# expression: {root.GetDiagnostics().First().GetMessage()}");
            return null;
        }

        while (root is ParenthesizedExpressionSyntax p) root = p.Expression;

        switch (root)
        {
            case InvocationExpressionSyntax inv when RightmostName(inv.Expression) is { } n:
                return new CompiledPattern(rule, root, placeholders, PatternRootKind.Invocation, n);
            case MemberAccessExpressionSyntax ma:
                return new CompiledPattern(rule, root, placeholders, PatternRootKind.MemberAccess, ma.Name.Identifier.ValueText);
            case ObjectCreationExpressionSyntax oc when RightmostTypeName(oc.Type) is { } t:
                return new CompiledPattern(rule, root, placeholders, PatternRootKind.ObjectCreation, t);
            case IdentifierNameSyntax id when !placeholders.ContainsKey(id.Identifier.ValueText):
                return new CompiledPattern(rule, root, placeholders, PatternRootKind.Identifier, id.Identifier.ValueText);
            default:
                errors.Add("'match' must be a method call, member access, 'new' expression or name (statement patterns are not supported yet)");
                return null;
        }
    }

    internal static string? RightmostName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
        SimpleNameSyntax sn => sn.Identifier.ValueText,
        MemberBindingExpressionSyntax mb => mb.Name.Identifier.ValueText,
        _ => null,
    };

    internal static string? RightmostTypeName(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax q => q.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
        SimpleNameSyntax s => s.Identifier.ValueText,
        _ => null,
    };
}
