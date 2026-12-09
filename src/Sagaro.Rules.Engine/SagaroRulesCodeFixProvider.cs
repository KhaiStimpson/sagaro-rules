using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Sagaro.Rules.Engine.Authoring;
using Sagaro.Rules.Engine.Discovery;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Sagaro.Rules.Engine;

/// <summary>
/// Applies a rule's <c>replace</c> template (supports Fix All), and turns SR9000 suggestions
/// into rule files.
/// </summary>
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
        foreach (var diagnostic in context.Diagnostics)
        {
            if (!diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropReplacement, out var replacement) || replacement is null) continue;
            diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropRuleId, out var ruleId);

            context.RegisterCodeFix(
                CodeAction.Create(
                    $"Replace with {replacement} ({ruleId})",
                    ct => ApplyReplacementsAsync(context.Document, ImmutableArray.Create(diagnostic), ct),
                    equivalenceKey: "SagaroRules.Replace." + ruleId),
                diagnostic);
        }
        return Task.CompletedTask;
    }

    private static async Task<Document> ApplyReplacementsAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken ct)
    {
        var root = await document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(ct).ConfigureAwait(false);
        if (root is null || model is null) return document;

        var edits = new Dictionary<SyntaxNode, ExpressionSyntax>();
        var neededUsings = new List<string>();
        foreach (var diagnostic in diagnostics)
        {
            if (!diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropReplacement, out var replacement) || replacement is null) continue;
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            node = node.AncestorsAndSelf().OfType<ExpressionSyntax>().FirstOrDefault(n => n.Span == diagnostic.Location.SourceSpan) ?? node;
            if (edits.Keys.Any(k => k.Span.Contains(node.Span) || node.Span.Contains(k.Span))) continue; // nested match: next pass

            var parsed = SyntaxFactory.ParseExpression(replacement);
            edits[node] = parsed.WithTriviaFrom(node).WithAdditionalAnnotations(Formatter.Annotation);

            // Only add usings when the replacement doesn't already bind here (respects global usings).
            var binds = model.GetSpeculativeSymbolInfo(node.SpanStart, parsed, SpeculativeBindingOption.BindAsExpression).Symbol is not null;
            if (!binds && diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropUsings, out var usings) && !string.IsNullOrWhiteSpace(usings))
                neededUsings.AddRange(usings!.Split(';').Where(s => !string.IsNullOrWhiteSpace(s)));
        }

        SyntaxNode newRoot = root.ReplaceNodes(edits.Keys, (original, _) => edits[original]);
        if (newRoot is CompilationUnitSyntax unit)
        {
            foreach (var ns in neededUsings.Distinct())
            {
                if (unit.Usings.Any(x => x.Name?.ToString() == ns)) continue;
                unit = unit.AddUsings(SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(ns)).WithAdditionalAnnotations(Formatter.Annotation));
            }
            newRoot = unit;
        }
        return document.WithSyntaxRoot(newRoot);
    }
}

/// <summary>Turns SR9000 suggestions into rule files. No Fix All: creating a rule is a one-off.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SuggestionCodeFixProvider)), Shared]
public sealed class SuggestionCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create(Descriptors.SuggestionId);

    public override FixAllProvider? GetFixAllProvider() => null;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics) RegisterSuggestionFixes(context, diagnostic);
        return Task.CompletedTask;
    }

    private static void RegisterSuggestionFixes(CodeFixContext context, Diagnostic diagnostic)
    {
        var p = diagnostic.Properties;
        var draft = new RuleDraft
        {
            Title = p[DiscoveryAnalyzer.PropTitle] ?? "Sagaro rule",
            Message = p[DiscoveryAnalyzer.PropMessage],
            Match = p[DiscoveryAnalyzer.PropMatch] ?? "",
            Replace = p[DiscoveryAnalyzer.PropReplace],
            CreatedFrom = "discovery (unused wrapper)",
        };
        if (p.TryGetValue(DiscoveryAnalyzer.PropUsings, out var u) && !string.IsNullOrEmpty(u)) draft.Usings.Add(u!);

        foreach (var layer in new[] { RuleLayer.Repo, RuleLayer.Project })
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    $"Sagaro Rules: create {(layer == RuleLayer.Repo ? "repo" : "project")} rule \"{draft.Title}\"",
                    _ => Task.FromResult(RuleFileWriter.AddRule(context.Document.Project, draft, layer)),
                    equivalenceKey: "SagaroRules.Suggest." + layer),
                diagnostic);
        }
    }

}
