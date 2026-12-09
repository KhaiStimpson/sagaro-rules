using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Matching;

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
    /// An edit replaces the expression, statement or attribute at its span with code of the same kind.
    /// With a <paramref name="model"/>, a using is only added when the replacement doesn't already bind (respects global usings).
    /// </summary>
    public static SyntaxNode Apply(SyntaxNode root, SemanticModel? model, IEnumerable<RuleEdit> edits)
    {
        Dictionary<SyntaxNode, SyntaxNode> replacements = [];
        List<string> neededUsings = [];
        foreach (RuleEdit edit in edits)
        {
            SyntaxNode node = root.FindNode(edit.Span, getInnermostNodeForTie: true);
            // The outermost node at exactly the span: [Obsolete] is an attribute, not just its name.
            node = node.AncestorsAndSelf().TakeWhile(n => n.Span == edit.Span).LastOrDefault(n => n is ExpressionSyntax or StatementSyntax or AttributeSyntax) ?? node;
            if (replacements.Keys.Any(k => k.Span.Contains(node.Span) || node.Span.Contains(k.Span)))
            {
                continue; // nested match: next pass
            }

            if (Parse(node, edit.Replacement) is not { } parsed)
            {
                continue;
            }

            replacements[node] = parsed.WithTriviaFrom(node).WithAdditionalAnnotations(Formatter.Annotation);
            if (model is null || !Binds(model, node.SpanStart, parsed))
            {
                neededUsings.AddRange(edit.Usings.Where(s => !string.IsNullOrWhiteSpace(s)));
            }
        }

        SyntaxNode newRoot = root.ReplaceNodes(replacements.Keys, (original, _) => replacements[original]);
        return newRoot is CompilationUnitSyntax unit ? AddUsings(unit, neededUsings.Distinct()) : newRoot;
    }

    /// <summary>
    /// Adds <c>[attribute]</c> to each class or method whose name is at one of <paramref name="identifierSpans"/> (a
    /// <c>require</c> finding's span), with a <c>using</c> for its namespace when the short name doesn't already bind to it.
    /// </summary>
    public static async Task<Document> AddAttributeAsync(Document document, IEnumerable<TextSpan> identifierSpans, string attributeType, CancellationToken cancellationToken)
    {
        SyntaxNode? root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        SemanticModel? model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is not CompilationUnitSyntax unit)
        {
            return document;
        }

        string shortName = SymbolNames.ShortAttributeName(attributeType);
        string ns = SymbolNames.NamespaceOf(attributeType);
        List<MemberDeclarationSyntax> declarations = [.. identifierSpans
            .Select(span => unit.FindToken(span.Start).Parent?.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault())
            .Where(d => d is not null)
            .Select(d => d!)
            .Distinct()];
        if (declarations.Count == 0)
        {
            return document;
        }

        string name = shortName;
        bool needsUsing = false;
        if (model is not null && ns.Length > 0)
        {
            AttributeSyntax probe = SyntaxFactory.Attribute(SyntaxFactory.IdentifierName(shortName));
            INamedTypeSymbol? bound = model.GetSpeculativeSymbolInfo(declarations[0].SpanStart, probe).Symbol?.ContainingType;
            if (bound is null)
            {
                needsUsing = true;
            }
            else if (!SymbolNames.IsAttributeNamed(bound, attributeType))
            {
                name = ns + "." + shortName; // the short name means something else here
            }
        }

        SyntaxTrivia endOfLine = EndOfLine(unit);
        CompilationUnitSyntax rewritten = unit.ReplaceNodes(declarations, (original, _) => WithAttribute(original, name, endOfLine));
        if (needsUsing)
        {
            rewritten = AddUsings(rewritten, [ns]);
        }

        Document changed = document.WithSyntaxRoot(rewritten);
        return await Formatter.FormatAsync(changed, Formatter.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static MemberDeclarationSyntax WithAttribute(MemberDeclarationSyntax declaration, string name, SyntaxTrivia endOfLine)
    {
        SyntaxTriviaList leading = declaration.GetLeadingTrivia();
        SyntaxTriviaList indentation = leading.Count > 0 && leading.Last().IsKind(SyntaxKind.WhitespaceTrivia)
            ? SyntaxFactory.TriviaList(leading.Last())
            : SyntaxFactory.TriviaList();
        AttributeListSyntax list = SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Attribute(SyntaxFactory.ParseName(name))))
            .WithLeadingTrivia(leading)
            .WithTrailingTrivia(endOfLine);
        MemberDeclarationSyntax stripped = declaration.WithLeadingTrivia(indentation);
        return stripped.WithAttributeLists(stripped.AttributeLists.Insert(0, list));
    }

    private static SyntaxNode? Parse(SyntaxNode node, string replacement) => node switch
    {
        StatementSyntax => SyntaxFactory.ParseStatement(replacement),
        AttributeSyntax => CompiledPattern.ParseAttribute(replacement),
        _ => SyntaxFactory.ParseExpression(replacement),
    };

    /// <summary>Does the replacement already bind here (so its usings are in scope)? For a statement, every call and <c>new</c> in it must.</summary>
    private static bool Binds(SemanticModel model, int position, SyntaxNode replacement)
    {
        switch (replacement)
        {
            case ExpressionSyntax expression:
                return model.GetSpeculativeSymbolInfo(position, expression, SpeculativeBindingOption.BindAsExpression).Symbol is not null;
            case AttributeSyntax attribute:
                return model.GetSpeculativeSymbolInfo(position, attribute).Symbol is not null;
            default:
                List<ExpressionSyntax> parts = [.. replacement.DescendantNodes().OfType<ExpressionSyntax>()
                    .Where(e => e is InvocationExpressionSyntax or ObjectCreationExpressionSyntax)];
                return parts.All(e => model.GetSpeculativeSymbolInfo(position, e, SpeculativeBindingOption.BindAsExpression).Symbol is not null);
        }
    }

    /// <summary>Adds each missing using, in order among the existing ones (System first, then alphabetical).</summary>
    private static CompilationUnitSyntax AddUsings(CompilationUnitSyntax unit, IEnumerable<string> namespaces)
    {
        foreach (string ns in namespaces)
        {
            if (unit.Usings.Any(x => x.Alias is null && x.StaticKeyword.IsKind(SyntaxKind.None) && x.Name?.ToString() == ns))
            {
                continue;
            }

            UsingDirectiveSyntax directive = SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(ns))
                .NormalizeWhitespace()
                .WithTrailingTrivia(EndOfLine(unit))
                .WithAdditionalAnnotations(Formatter.Annotation);
            int index = 0;
            while (index < unit.Usings.Count && UsingOrder(unit.Usings[index].Name?.ToString() ?? "", ns) < 0
                && unit.Usings[index].Alias is null && unit.Usings[index].StaticKeyword.IsKind(SyntaxKind.None))
            {
                index++;
            }

            if (index == 0 && unit.Usings.Count > 0)
            {
                // Keep a file header (comments before the first using) at the top.
                UsingDirectiveSyntax first = unit.Usings[0];
                directive = directive.WithLeadingTrivia(first.GetLeadingTrivia());
                unit = unit.ReplaceNode(first, first.WithLeadingTrivia(SyntaxFactory.TriviaList()));
            }

            unit = unit.WithUsings(unit.Usings.Insert(index, directive));
        }

        return unit;
    }

    /// <summary>The file's own line ending (LF when it has none yet).</summary>
    private static SyntaxTrivia EndOfLine(SyntaxNode root) =>
        root.DescendantTrivia().FirstOrDefault(t => t.IsKind(SyntaxKind.EndOfLineTrivia)) is { RawKind: (int)SyntaxKind.EndOfLineTrivia } eol
            ? eol
            : SyntaxFactory.EndOfLine("\n");

    private static int UsingOrder(string a, string b)
    {
        bool aSystem = a == "System" || a.StartsWith("System.", StringComparison.Ordinal);
        bool bSystem = b == "System" || b.StartsWith("System.", StringComparison.Ordinal);
        return aSystem != bSystem ? (aSystem ? -1 : 1) : string.CompareOrdinal(a, b);
    }
}
