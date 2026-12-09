using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Inference;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests.Inference;

/// <summary>
/// The round-trip property of an inferred rule: filling <c>replace</c> with the code each placeholder bound to in
/// <c>before</c> gives back <c>after</c> (and, without qualification, filling <c>match</c> gives back <c>before</c>).
/// </summary>
internal static class RoundTrip
{
    public static void ShouldReproduceAfter(this InferenceResult result, string after) =>
        Normalize(Matcher.Fill(result.Replace.ShouldNotBeNull(), Bindings(result))).ShouldBe(Normalize(after));

    public static void ShouldReproduceBefore(this InferenceResult result, string before) =>
        Normalize(Matcher.Fill(result.Match.ShouldNotBeNull(), Bindings(result))).ShouldBe(Normalize(before));

    public static void ShouldRoundTrip(this InferenceResult result, string before, string after)
    {
        result.ShouldReproduceBefore(before);
        result.ShouldReproduceAfter(after);
    }

    public static void ShouldCompile(this InferenceResult result)
    {
        PatternCompileResult compiled = CompiledPattern.Compile(new Rule { Id = "SR0001", Match = result.Match.ShouldNotBeNull() });

        compiled.Error.ShouldBeNull();
    }

    /// <summary>Whitespace- and parenthesis-insensitive form of an expression or statement list.</summary>
    public static string Normalize(string code)
    {
        ExpressionSyntax expression = SyntaxFactory.ParseExpression(code);
        SyntaxNode node = expression.ContainsDiagnostics ? SyntaxFactory.ParseStatement("{" + code + "\n}") : expression;
        return new ParenthesesRemover().Visit(node).NormalizeWhitespace().ToFullString();
    }

    private static MatchResult Bindings(InferenceResult result) =>
        new(result.Bindings.ToDictionary(b => b.Placeholder, b => SyntaxFactory.ParseExpression(b.Code)));

    private sealed class ParenthesesRemover : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitParenthesizedExpression(ParenthesizedExpressionSyntax node) => Visit(node.Expression);
    }
}
