using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Engine.Authoring;

namespace Sagaro.Rules.Engine.Discovery;

/// <summary>Turns SR9000 suggestions into rule files. No Fix All: creating a rule is a one-off.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SuggestionCodeFixProvider)), Shared]
public sealed class SuggestionCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create(RuleIds.SuggestionId);

    public override FixAllProvider? GetFixAllProvider() => null;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (Diagnostic diagnostic in context.Diagnostics)
        {
            RegisterSuggestionFixes(context, diagnostic);
        }

        return Task.CompletedTask;
    }

    private static void RegisterSuggestionFixes(CodeFixContext context, Diagnostic diagnostic)
    {
        ImmutableDictionary<string, string?> p = diagnostic.Properties;
        if (!p.TryGetValue(DiscoveryAnalyzer.PropMatch, out string? match))
        {
            return; // a nullability-only suggestion: NullabilityAttributeCodeFixProvider handles it
        }

        RuleDraft draft = new()
        {
            Title = p[DiscoveryAnalyzer.PropTitle] ?? "Sagaro rule",
            Message = p[DiscoveryAnalyzer.PropMessage],
            Match = match ?? "",
            Replace = p[DiscoveryAnalyzer.PropReplace],
            CreatedFrom = WrapperMessages.UnusedWrapperOrigin,
        };
        if (p.TryGetValue(DiscoveryAnalyzer.PropUsings, out string? u) && !string.IsNullOrEmpty(u))
        {
            draft.Usings.Add(u!);
        }

        foreach (RuleLayer layer in new[] { RuleLayer.Repo, RuleLayer.Project })
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    $"Sagaro Rules: create {(layer == RuleLayer.Repo ? "repo" : "project")} rule \"{draft.Title}\"",
                    _ => Task.FromResult(RuleDocumentWriter.AddRule(context.Document.Project, draft, layer)),
                    equivalenceKey: "SagaroRules.Suggest." + layer),
                diagnostic);
        }
    }
}
