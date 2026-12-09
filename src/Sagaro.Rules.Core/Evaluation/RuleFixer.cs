using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>
/// Applies rule replacements to a document in one pass: every replacement, then each needed using once.
/// (Roslyn's BatchFixer drops overlapping edits, and every fix wanting the same using overlaps.)
/// Nested matches are skipped and left for the next pass. Used by the code fix (single and Fix All) and the CLI.
/// </summary>
public static class RuleFixer
{
    /// <summary>Applies <paramref name="findings"/> that have a replacement, and formats what changed.</summary>
    public static Task<Document> ApplyAsync(Document document, IEnumerable<RuleFinding> findings, CancellationToken cancellationToken) =>
        ApplyAsync(document, findings.Select(RuleEdit.From).Where(e => e is not null).Select(e => e!), cancellationToken);

    /// <summary>Applies <paramref name="edits"/> and formats what changed.</summary>
    public static async Task<Document> ApplyAsync(Document document, IEnumerable<RuleEdit> edits, CancellationToken cancellationToken)
    {
        SyntaxNode? root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        SemanticModel? model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        Document changed = document.WithSyntaxRoot(Apply(root, model, edits));
        return await Formatter.FormatAsync(changed, Formatter.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The syntax-level rewrite (no formatting): replaced nodes and added usings carry <see cref="Formatter.Annotation"/>.
    /// With a <paramref name="model"/>, a using is only added when the replacement doesn't already bind (respects global usings).
    /// </summary>
    public static SyntaxNode Apply(SyntaxNode root, SemanticModel? model, IEnumerable<RuleEdit> edits)
    {
        Dictionary<SyntaxNode, ExpressionSyntax> replacements = [];
        List<string> neededUsings = [];
        foreach (RuleEdit edit in edits)
        {
            SyntaxNode node = root.FindNode(edit.Span, getInnermostNodeForTie: true);
            node = node.AncestorsAndSelf().OfType<ExpressionSyntax>().FirstOrDefault(n => n.Span == edit.Span) ?? node;
            if (replacements.Keys.Any(k => k.Span.Contains(node.Span) || node.Span.Contains(k.Span)))
            {
                continue; // nested match: next pass
            }

            ExpressionSyntax parsed = SyntaxFactory.ParseExpression(edit.Replacement);
            replacements[node] = parsed.WithTriviaFrom(node).WithAdditionalAnnotations(Formatter.Annotation);

            bool binds = model?.GetSpeculativeSymbolInfo(node.SpanStart, parsed, SpeculativeBindingOption.BindAsExpression).Symbol is not null;
            if (!binds)
            {
                neededUsings.AddRange(edit.Usings.Where(s => !string.IsNullOrWhiteSpace(s)));
            }
        }

        SyntaxNode newRoot = root.ReplaceNodes(replacements.Keys, (original, _) => replacements[original]);
        if (newRoot is not CompilationUnitSyntax unit)
        {
            return newRoot;
        }

        foreach (string ns in neededUsings.Distinct())
        {
            if (unit.Usings.Any(x => x.Name?.ToString() == ns))
            {
                continue;
            }

            unit = unit.AddUsings(SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(ns)).WithAdditionalAnnotations(Formatter.Annotation));
        }

        return unit;
    }
}
