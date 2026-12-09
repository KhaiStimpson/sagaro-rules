using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Sagaro.Rules.Engine;

/// <summary>Applies a rule's <c>replace</c> template (supports Fix All).</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SagaroRulesCodeFixProvider)), Shared]
public sealed class SagaroRulesCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        Descriptors.Pool.Select(d => d.Id).ToImmutableArray();

    /// <summary>
    /// One pass per document: every replacement, then each needed using once. (The built-in
    /// BatchFixer drops overlapping edits, and every fix wanting the same using overlaps.)
    /// </summary>
    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create((_, document, diagnostics) => ApplyReplacementsAsync(document, diagnostics, CancellationToken.None)!);

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (Diagnostic diagnostic in context.Diagnostics)
        {
            if (!diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropReplacement, out string? replacement) || replacement is null)
            {
                continue;
            }

            diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropRuleId, out string? ruleId);

            context.RegisterCodeFix(
                CodeAction.Create(
                    $"Replace with {replacement} ({ruleId})",
                    ct => ApplyReplacementsAsync(context.Document, ImmutableArray.Create(diagnostic), ct),
                    equivalenceKey: "SagaroRules.Replace." + ruleId),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static async Task<Document> ApplyReplacementsAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        SyntaxNode? root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        SemanticModel? model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return document;
        }

        Dictionary<SyntaxNode, ExpressionSyntax> edits = [];
        List<string> neededUsings = [];
        foreach (Diagnostic diagnostic in diagnostics)
        {
            if (!diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropReplacement, out string? replacement) || replacement is null)
            {
                continue;
            }

            SyntaxNode node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            node = node.AncestorsAndSelf().OfType<ExpressionSyntax>().FirstOrDefault(n => n.Span == diagnostic.Location.SourceSpan) ?? node;
            if (edits.Keys.Any(k => k.Span.Contains(node.Span) || node.Span.Contains(k.Span)))
            {
                continue; // nested match: next pass
            }

            ExpressionSyntax parsed = SyntaxFactory.ParseExpression(replacement);
            edits[node] = parsed.WithTriviaFrom(node).WithAdditionalAnnotations(Formatter.Annotation);

            // Only add usings when the replacement doesn't already bind here (respects global usings).
            bool binds = model.GetSpeculativeSymbolInfo(node.SpanStart, parsed, SpeculativeBindingOption.BindAsExpression).Symbol is not null;
            if (!binds && diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropUsings, out string? usings) && !string.IsNullOrWhiteSpace(usings))
            {
                neededUsings.AddRange(usings!.Split(';').Where(s => !string.IsNullOrWhiteSpace(s)));
            }
        }

        SyntaxNode newRoot = root.ReplaceNodes(edits.Keys, (original, _) => edits[original]);
        if (newRoot is CompilationUnitSyntax unit)
        {
            foreach (string ns in neededUsings.Distinct())
            {
                if (unit.Usings.Any(x => x.Name?.ToString() == ns))
                {
                    continue;
                }

                unit = unit.AddUsings(SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(ns)).WithAdditionalAnnotations(Formatter.Annotation));
            }

            newRoot = unit;
        }

        return document.WithSyntaxRoot(newRoot);
    }
}
