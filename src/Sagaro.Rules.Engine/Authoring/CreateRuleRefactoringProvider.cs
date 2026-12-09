using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Engine.Authoring;

/// <summary>
/// Highlight code → Ctrl+. → "Sagaro Rules: ...". This lives in the analyzer package, so it
/// shows up in the lightbulb in Visual Studio and VS Code (C# Dev Kit) with no extension.
/// </summary>
[ExportCodeRefactoringProvider(LanguageNames.CSharp, Name = nameof(CreateRuleRefactoringProvider)), Shared]
public sealed class CreateRuleRefactoringProvider : CodeRefactoringProvider
{
    public override async Task ComputeRefactoringsAsync(CodeRefactoringContext context)
    {
        SyntaxNode? root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        SemanticModel? model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        SyntaxNode? target = FindTarget(root, context.Span);
        if (target is null)
        {
            return;
        }

        foreach ((string label, RuleDraft draft) in BuildDrafts(target, model, context.Document, context.CancellationToken))
        {
            foreach (RuleLayer layer in new[] { RuleLayer.Repo, RuleLayer.Project })
            {
                string where = layer == RuleLayer.Repo ? "repo rule" : "project rule";
                context.RegisterRefactoring(CodeAction.Create(
                    $"Sagaro Rules: {label} ({where})",
                    _ => Task.FromResult(RuleDocumentWriter.AddRule(context.Document.Project, draft, layer)),
                    equivalenceKey: $"SagaroRules.Create.{label}.{layer}"));
            }
        }
    }

    /// <summary>
    /// A selected statement (the selection covers exactly it), or the call / member access / 'new' / attribute that the
    /// selection or caret is on. Declarations get nothing.
    /// </summary>
    private static SyntaxNode? FindTarget(SyntaxNode root, TextSpan span)
    {
        SyntaxNode node = root.FindNode(span, getInnermostNodeForTie: true);
        if (!span.IsEmpty && node.AncestorsAndSelf().OfType<StatementSyntax>().FirstOrDefault(s => s.Span == span) is { } statement and not BlockSyntax)
        {
            return statement;
        }

        foreach (SyntaxNode n in node.AncestorsAndSelf())
        {
            switch (n)
            {
                case AttributeSyntax attribute:
                    return attribute;
                case InvocationExpressionSyntax inv:
                    return inv;
                case ObjectCreationExpressionSyntax oc:
                    return oc;
                case MemberAccessExpressionSyntax ma when ma.Parent is not InvocationExpressionSyntax:
                    return ma;
                case StatementSyntax or MemberDeclarationSyntax:
                    return null;
            }
        }

        return null;
    }

    private static IEnumerable<(string Label, RuleDraft Draft)> BuildDrafts(SyntaxNode target, SemanticModel model, Document document, CancellationToken cancellationToken)
    {
        if (SelectionGeneralizer.Generalize(target, model, cancellationToken) is not { } pattern)
        {
            yield break;
        }

        (string match, string display, ISymbol symbol) = (pattern.Match, pattern.Display, pattern.Symbol);
        string from = $"{Path.GetFileName(document.FilePath)}: {target}";

        // Ban rule: always available.
        yield return ($"warn on every {display}", new RuleDraft
        {
            Title = $"Don't use {display}",
            Message = $"{display} is not allowed here",
            Match = match,
            CreatedFrom = from,
        });

        // Replace rule: when the codebase already has a wrapper for this API, pre-fill the replacement.
        if (target is ExpressionSyntax && symbol is IMethodSymbol method)
        {
            foreach (Wrapper wrapper in WrapperDetector.FindWrappersOf(method, model.Compilation, cancellationToken).Take(1))
            {
                RuleDraft draft = new()
                {
                    Title = $"Use {wrapper.WrapperMethod.Name}() instead of {wrapper.WrappedDisplay}",
                    Message = $"Use {wrapper.Replace} instead of {wrapper.WrappedDisplay}",
                    Match = wrapper.Match,
                    Replace = wrapper.Replace,
                    CreatedFrom = from,
                };
                if (wrapper.Usings.Length > 0)
                {
                    draft.Usings.Add(wrapper.Usings);
                }

                yield return ($"replace with {wrapper.Replace.Replace("$", "")} everywhere", draft);
            }
        }
    }
}
