using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Engine.Discovery;

/// <summary>
/// Copies the wrapped API's nullability attributes onto a wrapper (SR9000), e.g. <c>[NotNullWhen(false)]</c> onto
/// <c>IsBlank</c>'s <c>value</c> parameter, so call sites rewritten to the wrapper keep their null-state.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(NullabilityAttributeCodeFixProvider)), Shared]
public sealed class NullabilityAttributeCodeFixProvider : CodeFixProvider
{
    private const string AttributeNamespace = "System.Diagnostics.CodeAnalysis";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create(RuleIds.SuggestionId);

    public override FixAllProvider? GetFixAllProvider() => null;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SyntaxNode? root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        foreach (Diagnostic diagnostic in context.Diagnostics)
        {
            if (!diagnostic.Properties.TryGetValue(DiscoveryAnalyzer.PropNullability, out string? encoded) || string.IsNullOrEmpty(encoded)
                || root?.FindToken(diagnostic.Location.SourceSpan.Start).Parent?.FirstAncestorOrSelf<MethodDeclarationSyntax>() is not { } method)
            {
                continue;
            }

            List<(string? Parameter, string Attribute)> gaps = encoded!
                .Split('\n')
                .Select(line => line.Split('\t'))
                .Where(parts => parts.Length == 2)
                .Select(parts => (parts[0].Length == 0 ? null : parts[0], parts[1]))
                .ToList();
            string target = string.Join(" and ", gaps.Select(g => $"{g.Attribute} to {method.Identifier.ValueText}'s {(g.Parameter is null ? "return value" : g.Parameter + " parameter")}"));
            Document document = context.Document;
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Sagaro Rules: add " + target,
                    ct => AddAttributesAsync(document, method, gaps, ct),
                    equivalenceKey: "SagaroRules.CopyNullability"),
                diagnostic);
        }
    }

    private static async Task<Document> AddAttributesAsync(Document document, MethodDeclarationSyntax method, List<(string? Parameter, string Attribute)> gaps, CancellationToken cancellationToken)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        SemanticModel model = (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
        bool needsUsing = !gaps.All(g => Binds(model, method.SpanStart, AttributeName(g.Attribute)));

        MethodDeclarationSyntax updated = method;
        foreach ((string? parameter, string attribute) in gaps)
        {
            if (parameter is null)
            {
                updated = updated.AddAttributeLists(ParseReturnAttribute(attribute).WithAdditionalAnnotations(Formatter.Annotation));
                continue;
            }

            ParameterSyntax? p = updated.ParameterList.Parameters.FirstOrDefault(x => x.Identifier.ValueText == parameter);
            if (p is null)
            {
                continue;
            }

            AttributeListSyntax list = ParseParameterAttribute(attribute).WithLeadingTrivia(p.GetLeadingTrivia()).WithTrailingTrivia(SyntaxFactory.Space);
            updated = updated.ReplaceNode(p, p.WithoutLeadingTrivia().WithAttributeLists(p.AttributeLists.Insert(0, list)));
        }

        CompilationUnitSyntax unit = (CompilationUnitSyntax)root.ReplaceNode(method, updated);
        if (needsUsing && !unit.Usings.Any(u => u.Name?.ToString() == AttributeNamespace))
        {
            UsingDirectiveSyntax directive = SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(AttributeNamespace));
            unit = unit.Usings.Count == 0
                ? unit.WithUsings(SyntaxFactory.SingletonList(directive.WithTrailingTrivia(SyntaxFactory.EndOfLine("\n"), SyntaxFactory.EndOfLine("\n"))))
                : unit.AddUsings(directive.WithTrailingTrivia(SyntaxFactory.EndOfLine("\n")));
        }

        return document.WithSyntaxRoot(unit);
    }

    private static bool Binds(SemanticModel model, int position, string name) =>
        model.LookupNamespacesAndTypes(position, name: name + "Attribute").Any(s => s.ContainingNamespace?.ToDisplayString() == AttributeNamespace);

    private static string AttributeName(string attributeText)
    {
        string inner = attributeText.Trim('[', ']');
        int colon = inner.IndexOf(':');
        if (colon >= 0 && inner.Substring(0, colon).Trim() == "return")
        {
            inner = inner.Substring(colon + 1).Trim();
        }

        int paren = inner.IndexOf('(');
        return paren < 0 ? inner : inner.Substring(0, paren);
    }

    private static AttributeListSyntax ParseParameterAttribute(string attribute) =>
        SyntaxFactory.ParseParameterList("(" + attribute + " object p)").Parameters[0].AttributeLists[0].WithoutTrivia();

    private static AttributeListSyntax ParseReturnAttribute(string attribute)
    {
        CompilationUnitSyntax parsed = SyntaxFactory.ParseCompilationUnit("class C { " + attribute + " void M() { } }");
        return parsed.DescendantNodes().OfType<MethodDeclarationSyntax>().First().AttributeLists[0].WithoutTrivia();
    }
}
