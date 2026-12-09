using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Inference;

/// <summary>
/// Turns a review suggestion into the minimal before/after pair: drop the tokens both versions share at the start
/// and end, then widen what's left to the smallest whole expression or statement(s) on both sides.
/// <c>if (string.IsNullOrWhiteSpace(customer.Name)) return;</c> → <c>if (customer.Name.IsBlank()) return;</c>
/// gives <c>string.IsNullOrWhiteSpace(customer.Name)</c> → <c>customer.Name.IsBlank()</c>.
/// </summary>
public static class SuggestionPairExtractor
{
    private const string SnippetPrefix = "class __SrSnippet\n{\nvoid M()\n{\n";
    private const string SnippetSuffix = "\n}\n}\n";

    /// <summary>
    /// From what GitHub gives for a review comment: the file, the commented line range (1-based, inclusive; the
    /// same line twice for a single-line comment) and the body of its <c>```suggestion</c> block.
    /// </summary>
    public static SuggestionPairResult FromFile(string fileText, int startLine, int endLine, string suggestion)
    {
        string[] lines = SuggestionBlocks.Lines(fileText);
        if (startLine < 1 || endLine < startLine || endLine > lines.Length)
        {
            return SuggestionPairResult.Invalid(string.Format(
                CultureInfo.InvariantCulture, "Lines {0}-{1} are not in the file, which has {2} lines.", startLine, endLine, lines.Length));
        }

        List<string> replacement = suggestion.Length == 0 ? [] : [.. SuggestionBlocks.Lines(suggestion)];
        if (replacement.Count > 1 && replacement[replacement.Count - 1].Length == 0)
        {
            replacement.RemoveAt(replacement.Count - 1);
        }

        IEnumerable<string> after = lines.Take(startLine - 1).Concat(replacement).Concat(lines.Skip(endLine));
        return Trim(CSharpSyntaxTree.ParseText(string.Join("\n", lines)), CSharpSyntaxTree.ParseText(string.Join("\n", after)));
    }

    /// <summary>From two snippets (whole or partial lines), when the file isn't at hand.</summary>
    public static SuggestionPairResult FromSnippets(string before, string after) =>
        Trim(CSharpSyntaxTree.ParseText(SnippetPrefix + before + SnippetSuffix), CSharpSyntaxTree.ParseText(SnippetPrefix + after + SnippetSuffix));

    private static SuggestionPairResult Trim(SyntaxTree beforeTree, SyntaxTree afterTree)
    {
        SyntaxNode beforeRoot = beforeTree.GetRoot();
        SyntaxNode afterRoot = afterTree.GetRoot();
        List<SyntaxToken> before = Tokens(beforeRoot);
        List<SyntaxToken> after = Tokens(afterRoot);

        int prefix = 0;
        while (prefix < before.Count && prefix < after.Count && Same(before[prefix], after[prefix]))
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < before.Count - prefix && suffix < after.Count - prefix && Same(before[before.Count - 1 - suffix], after[after.Count - 1 - suffix]))
        {
            suffix++;
        }

        if (prefix + suffix == before.Count && prefix + suffix == after.Count)
        {
            return SuggestionPairResult.NoChange();
        }

        if (prefix + suffix == before.Count || prefix + suffix == after.Count)
        {
            // Pure insertion or deletion: include a neighbouring token so both sides have something to widen.
            if (prefix > 0)
            {
                prefix--;
            }
            else if (suffix > 0)
            {
                suffix--;
            }
            else
            {
                return SuggestionPairResult.Invalid("One side of the suggestion has no code.");
            }
        }

        while (true)
        {
            (int Start, int End)? beforeRange = Cover(beforeRoot, before, prefix, before.Count - suffix);
            (int Start, int End)? afterRange = Cover(afterRoot, after, prefix, after.Count - suffix);
            if (beforeRange is not { } b || afterRange is not { } a)
            {
                return SuggestionPairResult.Invalid("The change is not inside code that a rule can match (an expression or statements).");
            }

            int widerPrefix = Math.Min(b.Start, a.Start);
            int widerSuffix = Math.Min(before.Count - b.End, after.Count - a.End);
            if (widerPrefix == prefix && widerSuffix == suffix)
            {
                return SuggestionPairResult.Success(Text(beforeRoot, before, b), Text(afterRoot, after, a));
            }

            prefix = widerPrefix;
            suffix = widerSuffix;
        }
    }

    private static List<SyntaxToken> Tokens(SyntaxNode root) =>
        [.. root.DescendantTokens().Where(t => t.Span.Length > 0 && !t.IsKind(SyntaxKind.EndOfFileToken))];

    private static bool Same(SyntaxToken a, SyntaxToken b) => a.RawKind == b.RawKind && a.Text == b.Text;

    private static string Text(SyntaxNode root, List<SyntaxToken> tokens, (int Start, int End) range) =>
        root.GetText().ToString(TextSpan.FromBounds(tokens[range.Start].SpanStart, tokens[range.End - 1].Span.End));

    /// <summary>The token range of the smallest expression or run of statements that contains tokens [start, end).</summary>
    private static (int Start, int End)? Cover(SyntaxNode root, List<SyntaxToken> tokens, int start, int end)
    {
        TextSpan span = TextSpan.FromBounds(tokens[start].SpanStart, tokens[end - 1].Span.End);
        for (SyntaxNode? node = root.FindNode(span, getInnermostNodeForTie: true); node is not null; node = node.Parent)
        {
            if (!node.Span.Contains(span))
            {
                continue;
            }

            switch (node)
            {
                case BlockSyntax block when !block.OpenBraceToken.Span.IntersectsWith(span) && !block.CloseBraceToken.Span.IntersectsWith(span):
                    List<StatementSyntax> statements = [.. block.Statements.Where(s => s.Span.IntersectsWith(span))];
                    if (statements.Count > 0)
                    {
                        return Range(tokens, statements[0], statements[statements.Count - 1]);
                    }

                    break;

                case BlockSyntax { Parent: StatementSyntax }:
                case StatementSyntax and not BlockSyntax:
                    return Range(tokens, node, node);

                case ExpressionSyntax expression when IsStandalone(expression):
                    return Range(tokens, node, node);

                case MemberDeclarationSyntax or CompilationUnitSyntax:
                    return null;
            }
        }

        return null;
    }

    /// <summary>An expression a rule could match on its own: not a literal, a bare argument name, a member name or a type.</summary>
    private static bool IsStandalone(ExpressionSyntax e) =>
        e is not (LiteralExpressionSyntax or InitializerExpressionSyntax or PredefinedTypeSyntax)
        && !(e is IdentifierNameSyntax && e.Parent is ArgumentSyntax)
        && !SyntaxRoles.IsNamePart(e)
        && !(e.Parent is InvocationExpressionSyntax invocation && invocation.Expression == e)
        && e.Parent is not (NameColonSyntax or NameEqualsSyntax or InitializerExpressionSyntax)
        && !(e is TypeSyntax && SyntaxFacts.IsInTypeOnlyContext(e));

    private static (int Start, int End)? Range(List<SyntaxToken> tokens, SyntaxNode first, SyntaxNode last)
    {
        int start = tokens.FindIndex(t => t.SpanStart == first.GetFirstToken().SpanStart);
        int end = tokens.FindIndex(t => t.SpanStart == last.GetLastToken().SpanStart);
        return start < 0 || end < 0 ? null : (start, end + 1);
    }
}
