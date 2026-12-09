using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Engine;

/// <summary>Applies a rule's <c>replace</c> template (supports Fix All). The rewrite itself is Core's <see cref="RuleFixer"/>.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SagaroRulesCodeFixProvider)), Shared]
public sealed class SagaroRulesCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        Descriptors.Pool.Select(d => d.Id).ToImmutableArray();

    /// <summary>One pass per document (see <see cref="RuleFixer"/>), instead of the BatchFixer that drops overlapping using edits.</summary>
    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(async (context, document, diagnostics) =>
            await RuleFixer.ApplyAsync(document, ToEdits(diagnostics), context.CancellationToken).ConfigureAwait(false));

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (Diagnostic diagnostic in context.Diagnostics)
        {
            if (ToEdit(diagnostic) is not { } edit)
            {
                continue;
            }

            diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropRuleId, out string? ruleId);
            context.RegisterCodeFix(
                CodeAction.Create(
                    $"Replace with {edit.Replacement} ({ruleId})",
                    ct => RuleFixer.ApplyAsync(context.Document, [edit], ct),
                    equivalenceKey: "SagaroRules.Replace." + ruleId),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static IEnumerable<RuleEdit> ToEdits(ImmutableArray<Diagnostic> diagnostics)
    {
        foreach (Diagnostic diagnostic in diagnostics)
        {
            if (ToEdit(diagnostic) is { } edit)
            {
                yield return edit;
            }
        }
    }

    private static RuleEdit? ToEdit(Diagnostic diagnostic)
    {
        if (!diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropReplacement, out string? replacement) || replacement is null)
        {
            return null;
        }

        diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropUsings, out string? usings);
        string[] namespaces = (usings ?? "").Split([';'], StringSplitOptions.RemoveEmptyEntries);
        return new RuleEdit(diagnostic.Location.SourceSpan, replacement, namespaces);
    }
}
