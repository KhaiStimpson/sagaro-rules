using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Engine.Authoring;

/// <summary>
/// Highlight code → Ctrl+. → "Sagaro Rules: ...". This lives in the analyzer package, so it
/// shows up in the lightbulb in Visual Studio and VS Code (C# Dev Kit) with no extension.
/// </summary>
[ExportCodeRefactoringProvider(LanguageNames.CSharp, Name = nameof(CreateRuleRefactoringProvider)), Shared]
public sealed class CreateRuleRefactoringProvider : CodeRefactoringProvider
{
    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.CSharpErrorMessageFormat
        .WithMiscellaneousOptions(SymbolDisplayFormat.CSharpErrorMessageFormat.MiscellaneousOptions & ~SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public override async Task ComputeRefactoringsAsync(CodeRefactoringContext context)
    {
        SyntaxNode? root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        SemanticModel? model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        ExpressionSyntax? target = FindTarget(root, context.Span);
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

    /// <summary>The call / member access / 'new' that the selection or caret is on.</summary>
    private static ExpressionSyntax? FindTarget(SyntaxNode root, TextSpan span)
    {
        SyntaxNode node = root.FindNode(span, getInnermostNodeForTie: true);
        foreach (SyntaxNode n in node.AncestorsAndSelf())
        {
            switch (n)
            {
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

    private static IEnumerable<(string Label, RuleDraft Draft)> BuildDrafts(ExpressionSyntax target, SemanticModel model, Document document, CancellationToken cancellationToken)
    {
        ISymbol? symbol = model.GetSymbolInfo(target, cancellationToken).Symbol;
        if (symbol is null)
        {
            yield break;
        }

        (string? match, string display) = Generalize(target, symbol);
        if (match is null)
        {
            yield break;
        }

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
        if (symbol is IMethodSymbol method)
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

    /// <summary>
    /// Selection → pattern: arguments become typed placeholders named after the parameters,
    /// and the type is fully qualified so the pattern works from any file.
    /// </summary>
    private static (string? Match, string Display) Generalize(ExpressionSyntax target, ISymbol symbol)
    {
        switch (symbol)
        {
            case IMethodSymbol { MethodKind: MethodKind.Constructor } ctor:
                return ($"new {TypeName(ctor.ContainingType)}({string.Join(", ", ctor.Parameters.Select(Placeholder))})",
                        $"new {ctor.ContainingType.Name}(...)");

            case IMethodSymbol m:
                IMethodSymbol original = m.ReducedFrom ?? m;
                if (original.IsStatic && !original.IsExtensionMethod)
                {
                    return ($"{TypeName(m.ContainingType)}.{m.Name}({string.Join(", ", m.Parameters.Select(Placeholder))})",
                            $"{TypeName(m.ContainingType)}.{m.Name}(...)");
                }

                ITypeSymbol receiverType = m.ReducedFrom is not null ? m.ReceiverType! : m.ContainingType;
                return ($"$target:{TypeName(receiverType)}$.{m.Name}({string.Join(", ", m.Parameters.Select(Placeholder))})",
                        $"{receiverType.Name}.{m.Name}(...)");

            case IPropertySymbol or IFieldSymbol when symbol.IsStatic:
                return ($"{TypeName(symbol.ContainingType)}.{symbol.Name}", $"{TypeName(symbol.ContainingType)}.{symbol.Name}");

            case IPropertySymbol or IFieldSymbol:
                return ($"$target:{TypeName(symbol.ContainingType)}$.{symbol.Name}", $"{symbol.ContainingType.Name}.{symbol.Name}");
        }

        return (null, target.ToString());
    }

    private static string Placeholder(IParameterSymbol parameter) => $"${parameter.Name}:{parameter.Type.ToDisplayString(TypeFormat)}$";

    private static string TypeName(ITypeSymbol type) => type.ToDisplayString(TypeFormat);
}
