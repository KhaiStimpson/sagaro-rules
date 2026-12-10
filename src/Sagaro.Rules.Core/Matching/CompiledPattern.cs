using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Matching;

/// <summary>
/// A rule's <c>match</c> pattern parsed as real C#: an expression, one statement, or one attribute in brackets.
/// Placeholders like <c>$value:string$</c> become identifiers (<c>__sr_value</c>) so the pattern is an ordinary syntax tree.
/// </summary>
public sealed class CompiledPattern
{
    public const string PlaceholderPrefix = "__sr_";

    /// <summary>Matches <c>$name$</c> and <c>$name:Type$</c>; group 1 is the name, group 2 the type.</summary>
    public static readonly Regex PlaceholderRegex = new(@"\$([A-Za-z_][A-Za-z0-9_]*)(?::([^$]+))?\$", RegexOptions.Compiled);

    private const string Supported = "Start the pattern with a method call, member access, 'new' expression, name, literal, comparison or 'await', "
        + "e.g. System.DateTime.Now, or write one statement (ending in ';') or one attribute in brackets.";

    private readonly ConditionalWeakTable<Compilation, IReadOnlyDictionary<string, (TypeConstraint? Constraint, string? Problem)>> _constraints = new();

    private CompiledPattern(Rule rule, SyntaxNode root, IReadOnlyDictionary<string, Placeholder> placeholders, PatternRootKind kind, string keyName)
    {
        Rule = rule;
        Root = root;
        Placeholders = placeholders;
        Kind = kind;
        KeyName = keyName;
        DeclaredNames = new HashSet<string>(
            root.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken) && t.Parent is not SimpleNameSyntax).Select(t => t.ValueText),
            StringComparer.Ordinal);
    }

    public Rule Rule { get; }

    /// <summary>An <see cref="ExpressionSyntax"/>, a <see cref="StatementSyntax"/> or an <see cref="AttributeSyntax"/>.</summary>
    public SyntaxNode Root { get; }

    /// <summary>Keyed by the identifier used in <see cref="Root"/> (e.g. <c>__sr_value</c>).</summary>
    public IReadOnlyDictionary<string, Placeholder> Placeholders { get; }

    public PatternRootKind Kind { get; }

    /// <summary>The pre-filter name within <see cref="Kind"/> (method, member or type name; operator and operand name for comparisons).</summary>
    public string KeyName { get; }

    /// <summary>Names the pattern declares itself (lambda parameters, locals): matched up to renaming, never by symbol.</summary>
    internal IReadOnlyCollection<string> DeclaredNames { get; }

    public bool IsPlaceholder(IdentifierNameSyntax id) => Placeholders.ContainsKey(id.Identifier.ValueText);

    /// <summary>The typed placeholders' types resolved in <paramref name="compilation"/> (once per compilation), keyed like <see cref="Placeholders"/>.</summary>
    internal IReadOnlyDictionary<string, (TypeConstraint? Constraint, string? Problem)> ConstraintsIn(Compilation compilation) =>
        _constraints.GetValue(compilation, c => Placeholders
            .Where(p => p.Value.Type is not null)
            .ToDictionary(p => p.Key, p => (TypeConstraint.Resolve(c, p.Value, out string? problem), problem)));

    /// <summary>Compiles the rule's first (or only) pattern.</summary>
    public static PatternCompileResult Compile(Rule rule) => Compile(rule, rule.Match);

    /// <summary>Compiles <paramref name="match"/>, one of <paramref name="rule"/>'s patterns.</summary>
    public static PatternCompileResult Compile(Rule rule, string match)
    {
        Dictionary<string, Placeholder> placeholders = [];
        PlaceholderCode code = PlaceholderCode.Create(match);
        foreach (Match m in code.Placeholders)
        {
            string id = PlaceholderPrefix + m.Groups[1].Value;
            string? type = m.Groups[2].Success ? m.Groups[2].Value.Trim() : null;
            if (!placeholders.TryGetValue(id, out Placeholder? existing) || existing.Type is null)
            {
                placeholders[id] = new Placeholder(m.Groups[1].Value, type);
            }
        }

        bool IsPlaceholder(IdentifierNameSyntax id) => placeholders.ContainsKey(id.Identifier.ValueText);

        if (code.Code.Trim().StartsWith("[", StringComparison.Ordinal))
        {
            if (ParseAttribute(code.Code) is not { } attribute)
            {
                return PatternCompileResult.Failure("'match' looks like an attribute pattern but isn't one attribute in brackets. "
                    + "Write it like [System.Obsolete] or [System.Obsolete($message$)].");
            }

            return Success(attribute, PatternRootKind.Attribute, PatternKeys.AttributeKey(attribute)!);
        }

        ExpressionSyntax expression = SyntaxFactory.ParseExpression(code.Code);
        if (expression.ContainsDiagnostics)
        {
            return CompileStatement(rule, code, expression, placeholders);
        }

        while (expression is ParenthesizedExpressionSyntax p)
        {
            expression = p.Expression;
        }

        switch (expression)
        {
            case InvocationExpressionSyntax inv when RightmostName(inv.Expression) is { } n:
                return Success(expression, PatternRootKind.Invocation, n);
            case MemberAccessExpressionSyntax ma:
                return Success(expression, PatternRootKind.MemberAccess, ma.Name.Identifier.ValueText);
            case ObjectCreationExpressionSyntax oc when RightmostTypeName(oc.Type) is { } t:
                return Success(expression, PatternRootKind.ObjectCreation, t);
            case IdentifierNameSyntax id when !IsPlaceholder(id):
                return Success(expression, PatternRootKind.Identifier, id.Identifier.ValueText);
            case ConditionalAccessExpressionSyntax ca when PatternKeys.NameOf(ca.WhenNotNull, IsPlaceholder) is { } n:
                return Success(expression, PatternRootKind.ConditionalAccess, n);
            case AwaitExpressionSyntax aw when PatternKeys.NameOf(aw.Expression, IsPlaceholder) is { } n:
                return Success(expression, PatternRootKind.Await, n);
            case LiteralExpressionSyntax literal:
                return Success(expression, PatternRootKind.Literal, literal.Kind().ToString());
            case BinaryExpressionSyntax binary when PatternKeys.PreferredName(IsPlaceholder, binary.Left, binary.Right) is { } n:
                return Success(expression, PatternRootKind.Binary, PatternKeys.Family(binary.Kind()) + ":" + n);
            case PrefixUnaryExpressionSyntax prefix when PatternKeys.NameOf(prefix.Operand, IsPlaceholder) is { } n:
                return Success(expression, PatternRootKind.Unary, PatternKeys.UnaryKey(prefix.Kind(), n));
            case PostfixUnaryExpressionSyntax postfix when PatternKeys.NameOf(postfix.Operand, IsPlaceholder) is { } n:
                return Success(expression, PatternRootKind.Unary, PatternKeys.UnaryKey(postfix.Kind(), n));
            case BinaryExpressionSyntax or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax or AwaitExpressionSyntax or ConditionalAccessExpressionSyntax:
                return PatternCompileResult.Failure($"'match' ({match.Trim()}) is only placeholders and an operator, so it would match every {expression.Kind()}. "
                    + "Give it a fixed part: a method call, member access, 'new' expression, name or literal, e.g. $source$.Count() > 0.");
            default:
                return PatternCompileResult.Failure($"'match' is a {expression.Kind()} ({match.Trim()}), which Sagaro Rules can't match yet. " + Supported);
        }

        PatternCompileResult Success(SyntaxNode root, PatternRootKind kind, string key) =>
            PatternCompileResult.Success(new CompiledPattern(rule, root, placeholders, kind, key));
    }

    private static PatternCompileResult CompileStatement(Rule rule, PlaceholderCode code, ExpressionSyntax asExpression, Dictionary<string, Placeholder> placeholders)
    {
        if (SyntaxFactory.ParseStatement("{" + code.Code + "\n}") is BlockSyntax { ContainsDiagnostics: false } block)
        {
            if (block.Statements.Count != 1)
            {
                return PatternCompileResult.Failure($"'match' is {block.Statements.Count} statements; a statement pattern matches one statement at a time. "
                    + "Write one statement, e.g. if ($x$ == null) throw new System.ArgumentNullException(nameof($x$));");
            }

            StatementSyntax statement = block.Statements[0];
            if (statement is LocalFunctionStatementSyntax or LabeledStatementSyntax or EmptyStatementSyntax)
            {
                return PatternCompileResult.Failure($"'match' is a {statement.Kind()}, which Sagaro Rules can't match. " + Supported);
            }

            string key = statement is ExpressionStatementSyntax es
                ? PatternKeys.ExpressionStatementKey(PatternKeys.NameOf(es.Expression, id => placeholders.ContainsKey(id.Identifier.ValueText)))
                : statement.Kind().ToString();
            return PatternCompileResult.Success(new CompiledPattern(rule, statement, placeholders, PatternRootKind.Statement, key));
        }

        string trimmed = code.Code.TrimEnd();
        SyntaxNode described = trimmed.EndsWith(";", StringComparison.Ordinal) || trimmed.EndsWith("}", StringComparison.Ordinal)
            ? SyntaxFactory.ParseStatement(code.Code)
            : asExpression;
        return PatternCompileResult.Failure($"'match' isn't valid C#: {DescribeFirstError(described, code)}. "
            + "Write it as code you could paste into a method, with $name$ placeholders, e.g. string.IsNullOrWhiteSpace($value:string$).");
    }

    /// <summary>One attribute written in brackets (<c>[System.Obsolete]</c>), or null.</summary>
    internal static AttributeSyntax? ParseAttribute(string code)
    {
        CompilationUnitSyntax unit = SyntaxFactory.ParseCompilationUnit(code + "\nclass __sr_Target { }");
        return !unit.ContainsDiagnostics
            && unit.Members.Count == 1
            && unit.AttributeLists.Count == 0
            && unit.Members[0].AttributeLists.Count == 1
            && unit.Members[0].AttributeLists[0] is { Target: null, Attributes.Count: 1 } list
            ? list.Attributes[0]
            : null;
    }

    /// <summary>The C# parser's first message and where it is in the author's text, e.g. <c>) expected (column 27)</c>.</summary>
    internal static string DescribeFirstError(SyntaxNode parsed, PlaceholderCode code)
    {
        Diagnostic first = parsed.GetDiagnostics().First(d => d.Severity == DiagnosticSeverity.Error);
        int position = Math.Min(first.Location.SourceSpan.Start, code.Code.Length);
        string before = code.Code.Substring(0, position);
        int line = before.Count(c => c == '\n');
        int column = code.OriginalColumn(position);
        if (line > 0)
        {
            column -= code.OriginalColumn(before.LastIndexOf('\n') + 1) - 1;
        }

        string where = line > 0 ? $"line {line + 1}, column {column}" : $"column {column}";
        return $"{first.GetMessage(CultureInfo.InvariantCulture)} ({where})";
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
