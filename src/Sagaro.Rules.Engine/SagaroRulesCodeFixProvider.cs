using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Engine;

/// <summary>
/// Applies a rule's <c>replace</c> template, or for a <c>require</c> rule adds one of its attributes (each offered
/// separately). Both support Fix All; the rewrite itself is Core's <see cref="RuleFixer"/>.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SagaroRulesCodeFixProvider)), Shared]
public sealed class SagaroRulesCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        Descriptors.Pool.Select(d => d.Id).ToImmutableArray();

    /// <summary>One pass per document (see <see cref="RuleFixer"/>), instead of the BatchFixer that drops overlapping using edits.</summary>
    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(async (context, document, diagnostics) =>
        {
            if (context.CodeActionEquivalenceKey is { } key && key.StartsWith(AddAttributeKey, StringComparison.Ordinal))
            {
                string attribute = key.Substring(key.IndexOf(':') + 1);
                IEnumerable<Microsoft.CodeAnalysis.Text.TextSpan> spans = diagnostics.Where(d => AttributesOf(d).Contains(attribute)).Select(d => d.Location.SourceSpan);
                return await RuleFixer.AddAttributeAsync(document, spans, attribute, context.CancellationToken).ConfigureAwait(false);
            }

            return await RuleFixer.ApplyAsync(document, ToEdits(diagnostics), context.CancellationToken).ConfigureAwait(false);
        });

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (Diagnostic diagnostic in context.Diagnostics)
        {
            diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropRuleId, out string? ruleId);
            foreach (string attribute in AttributesOf(diagnostic))
            {
                context.RegisterCodeFix(
                    CodeAction.Create(
                        $"Add [{ShortName(attribute)}] ({ruleId})",
                        ct => RuleFixer.AddAttributeAsync(context.Document, [diagnostic.Location.SourceSpan], attribute, ct),
                        equivalenceKey: $"{AddAttributeKey}{ruleId}:{attribute}"),
                    diagnostic);
            }

            if (ToEdit(diagnostic) is not { } edit)
            {
                continue;
            }

            context.RegisterCodeFix(
                CodeAction.Create(
                    $"Replace with {edit.Replacement} ({ruleId})",
                    ct => RuleFixer.ApplyAsync(context.Document, [edit], ct),
                    equivalenceKey: "SagaroRules.Replace." + ruleId),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private const string AddAttributeKey = "SagaroRules.AddAttribute.";

    private static string[] AttributesOf(Diagnostic diagnostic) =>
        diagnostic.Properties.TryGetValue(SagaroRulesAnalyzer.PropAddAttributes, out string? attributes) && attributes is not null
            ? attributes.Split([';'], StringSplitOptions.RemoveEmptyEntries)
            : [];

    /// <summary><c>Microsoft.AspNetCore.Authorization.AuthorizeAttribute</c> → <c>Authorize</c>.</summary>
    private static string ShortName(string attribute)
    {
        string name = attribute.Substring(attribute.LastIndexOf('.') + 1);
        return name.Length > "Attribute".Length && name.EndsWith("Attribute", StringComparison.Ordinal) ? name.Substring(0, name.Length - "Attribute".Length) : name;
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
