using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// Picks the call, member access or <c>new</c> on the commented lines that a ban rule should flag, deterministically:
/// first one the reviewer's message names; then static members and constructors, innermost first (in
/// <c>DateTime.Now.AddDays(1)</c> that's <c>DateTime.Now</c>); then instance calls, outermost first; then by position.
/// Code that doesn't bind (types declared elsewhere in the repo) falls back to a pattern built from the syntax.
/// </summary>
public static class CodeUnderComment
{
    private const int MaxDisplay = 80;

    public static CodeSelection? Select(SemanticSource source, int startLine, int endLine, string message, CancellationToken cancellationToken)
    {
        List<ExpressionSyntax> candidates = [.. source.Tree.GetRoot(cancellationToken).DescendantNodes()
            .OfType<ExpressionSyntax>()
            .Where(IsCandidate)
            .Where(n => source.Lines(n) is var (start, end) && start >= startLine && end <= endLine)];
        if (candidates.Count == 0)
        {
            return null;
        }

        List<(ExpressionSyntax Node, GeneralizedPattern Pattern)> bound = [.. candidates
            .Select(n => (Node: n, Pattern: SelectionGeneralizer.Generalize(n, source.Model, cancellationToken)))
            .Where(c => c.Pattern is not null)
            .Select(c => (c.Node, c.Pattern!))];
        if (bound.Count > 0)
        {
            List<(ExpressionSyntax Node, GeneralizedPattern Pattern)> ranked = [.. bound
                .OrderBy(c => Mentions(message, NameOf(c.Pattern.Symbol)) ? 0 : 1)
                .ThenBy(c => IsStaticOrConstructor(c.Pattern) ? 0 : 1)
                .ThenBy(c => IsStaticOrConstructor(c.Pattern) ? c.Node.Span.Length : -c.Node.Span.Length)
                .ThenBy(c => c.Node.SpanStart)];
            (ExpressionSyntax node, GeneralizedPattern pattern) = ranked[0];
            string reason = Mentions(message, NameOf(pattern.Symbol))
                ? $"your message names `{NameOf(pattern.Symbol)}`"
                : IsStaticOrConstructor(pattern)
                    ? "it's the most specific static member or constructor there"
                    : "it's the outermost call there";
            return new CodeSelection(Display(node), pattern.Match, false, reason, Others(candidates, node));
        }

        List<(ExpressionSyntax Node, string Match)> syntactic = [.. candidates
            .Select(n => (Node: n, Match: SyntaxPattern(n)))
            .Where(c => c.Match is not null)
            .Select(c => (c.Node, c.Match!))
            .OrderBy(c => Mentions(message, CompiledName(c.Node)) ? 0 : 1)
            .ThenBy(c => c.Node is MemberAccessExpressionSyntax ? 1 : 0)
            .ThenByDescending(c => c.Node.Span.Length)
            .ThenBy(c => c.Node.SpanStart)];
        if (syntactic.Count == 0)
        {
            return null;
        }

        (ExpressionSyntax chosen, string match) = syntactic[0];
        string why = Mentions(message, CompiledName(chosen)) ? $"your message names `{CompiledName(chosen)}`" : "it's the outermost call there";
        return new CodeSelection(Display(chosen), match, true, why, Others(candidates, chosen));
    }

    private static bool IsCandidate(ExpressionSyntax node) =>
        node switch
        {
            InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } => false,
            InvocationExpressionSyntax or ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax => true,
            MemberAccessExpressionSyntax member => member.IsKind(SyntaxKind.SimpleMemberAccessExpression)
                && !(member.Parent is InvocationExpressionSyntax invocation && invocation.Expression == member),
            _ => false,
        };

    private static bool IsStaticOrConstructor(GeneralizedPattern pattern) => !pattern.Match.StartsWith("$target", StringComparison.Ordinal);

    private static string NameOf(ISymbol symbol) =>
        symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } ctor ? ctor.ContainingType.Name : symbol.Name;

    private static string CompiledName(ExpressionSyntax node) => node switch
    {
        InvocationExpressionSyntax invocation => invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            SimpleNameSyntax name => name.Identifier.ValueText,
            _ => "",
        },
        ObjectCreationExpressionSyntax creation => creation.Type.ToString().Split('.')[^1],
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        _ => "",
    };

    private static bool Mentions(string message, string name) =>
        name.Length > 0 && Regex.IsMatch(message, $@"(?<![A-Za-z0-9_]){Regex.Escape(name)}(?![A-Za-z0-9_])", RegexOptions.CultureInvariant);

    private static IReadOnlyList<string> Others(List<ExpressionSyntax> candidates, ExpressionSyntax chosen) =>
        [.. candidates.Where(c => c != chosen).Select(Display).Distinct(StringComparer.Ordinal)];

    private static string Display(SyntaxNode node)
    {
        string text = Regex.Replace(node.ToString(), @"\s+", " ");
        return text.Length <= MaxDisplay ? text : text[..(MaxDisplay - 3)] + "...";
    }

    /// <summary>A name-only pattern: arguments become placeholders, and a lower-case receiver (a variable) becomes <c>$target$</c>.</summary>
    private static string? SyntaxPattern(ExpressionSyntax node) => node switch
    {
        InvocationExpressionSyntax invocation => Callee(invocation.Expression) + "(" + Arguments(invocation.ArgumentList.Arguments.Count) + ")",
        ObjectCreationExpressionSyntax creation => $"new {creation.Type}({Arguments(creation.ArgumentList?.Arguments.Count ?? 0)})",
        MemberAccessExpressionSyntax member => Receiver(member.Expression) + "." + member.Name,
        _ => null,
    };

    private static string Callee(ExpressionSyntax expression) =>
        expression is MemberAccessExpressionSyntax member ? Receiver(member.Expression) + "." + member.Name : expression.ToString();

    private static string Receiver(ExpressionSyntax receiver) =>
        receiver is ThisExpressionSyntax
        || receiver is IdentifierNameSyntax { Identifier.ValueText: var name } && (name[0] == '_' || char.IsLower(name[0]))
        || receiver is InvocationExpressionSyntax or ElementAccessExpressionSyntax
            ? "$target$"
            : receiver.ToString();

    private static string Arguments(int count) => string.Join(", ", Enumerable.Range(1, count).Select(i => $"$arg{i}$"));
}

/// <summary>
/// The code under a <c>/rule</c> comment that the new rule bans: its text, the pattern, why it was picked and the other
/// candidates on those lines. <see cref="SyntaxOnly"/> is set when the code didn't bind and the pattern matches by name.
/// </summary>
public sealed record CodeSelection(string Code, string Match, bool SyntaxOnly, string Reason, IReadOnlyList<string> Alternatives);
