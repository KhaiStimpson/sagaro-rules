using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Matching;

namespace Sagaro.Rules.Core.Inference;

/// <summary>
/// Selection → pattern (design 8.1): arguments become typed placeholders named after the parameters,
/// and the type is fully qualified so the pattern works from any file. A selected statement keeps its shape:
/// the values it uses (locals, parameters, fields and member chains on them) become placeholders and type names are
/// fully qualified. A selected attribute becomes the qualified attribute without arguments (it matches any use).
/// </summary>
public static class SelectionGeneralizer
{
    /// <summary>
    /// The pattern for a selected call, member access or <c>new</c> (or an expression statement of one, which gives a
    /// statement pattern); null when the node doesn't bind to a method, constructor, property or field.
    /// </summary>
    public static GeneralizedPattern? Generalize(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        switch (node)
        {
            case AttributeSyntax attribute:
                return GeneralizeAttribute(attribute, model, cancellationToken);
            case StatementSyntax statement and not ExpressionStatementSyntax and not BlockSyntax:
                return GeneralizeStatement(statement, model, cancellationToken);
        }

        ExpressionSyntax? expression = node switch
        {
            ExpressionStatementSyntax statement => statement.Expression,
            ExpressionSyntax e => e,
            _ => null,
        };
        if (expression is null || model.GetSymbolInfo(expression, cancellationToken).Symbol is not { } symbol)
        {
            return null;
        }

        (string? match, string display) = Generalize(symbol);
        if (match is null)
        {
            return null;
        }

        return new GeneralizedPattern(node is ExpressionStatementSyntax ? match + ";" : match, display, symbol);
    }

    private static (string? Match, string Display) Generalize(ISymbol symbol)
    {
        switch (symbol)
        {
            case IMethodSymbol { MethodKind: MethodKind.Constructor } ctor:
                return ($"new {TypeNames.Of(ctor.ContainingType)}({Placeholders(ctor)})", $"new {ctor.ContainingType.Name}(...)");

            case IMethodSymbol m:
                IMethodSymbol original = m.ReducedFrom ?? m;
                if (original.IsStatic && !original.IsExtensionMethod)
                {
                    return ($"{TypeNames.Of(m.ContainingType)}.{m.Name}({Placeholders(m)})", $"{TypeNames.Of(m.ContainingType)}.{m.Name}(...)");
                }

                ITypeSymbol receiverType = m.ReducedFrom is not null ? m.ReceiverType! : m.ContainingType;
                return ($"$target:{TypeNames.Of(receiverType)}$.{m.Name}({Placeholders(m)})", $"{receiverType.Name}.{m.Name}(...)");

            case IPropertySymbol or IFieldSymbol when symbol.IsStatic:
                return ($"{TypeNames.Of(symbol.ContainingType)}.{symbol.Name}", $"{TypeNames.Of(symbol.ContainingType)}.{symbol.Name}");

            case IPropertySymbol or IFieldSymbol:
                return ($"$target:{TypeNames.Of(symbol.ContainingType)}$.{symbol.Name}", $"{symbol.ContainingType.Name}.{symbol.Name}");
        }

        return (null, symbol.Name);
    }

    private static string Placeholders(IMethodSymbol method) =>
        string.Join(", ", method.Parameters.Select(p => $"${p.Name}:{TypeNames.Of(p.Type)}$"));

    private static GeneralizedPattern? GeneralizeAttribute(AttributeSyntax attribute, SemanticModel model, CancellationToken cancellationToken)
    {
        if (model.GetSymbolInfo(attribute, cancellationToken).Symbol?.ContainingType is not { } type)
        {
            return null;
        }

        return new GeneralizedPattern($"[{PatternKeys.AttributeKey(TypeNames.Of(type))}]", $"[{PatternKeys.AttributeKey(type.Name)}]", type);
    }

    private static GeneralizedPattern? GeneralizeStatement(StatementSyntax statement, SemanticModel model, CancellationToken cancellationToken)
    {
        List<(TextSpan Span, string Text)> edits = [];
        Dictionary<ISymbol, string> names = new(SymbolEqualityComparer.Default);
        HashSet<string> taken = new(StringComparer.Ordinal);
        Collect(statement);
        if (edits.Count == 0 && !statement.DescendantNodes().Any(n => n is InvocationExpressionSyntax or ObjectCreationExpressionSyntax))
        {
            return null;
        }

        StringBuilder text = new(statement.ToString());
        foreach ((TextSpan span, string replacement) in edits.OrderByDescending(e => e.Span.Start))
        {
            text.Remove(span.Start - statement.SpanStart, span.Length).Insert(span.Start - statement.SpanStart, replacement);
        }

        ISymbol symbol = statement.DescendantNodes()
            .Where(n => n is InvocationExpressionSyntax or ObjectCreationExpressionSyntax)
            .Select(n => model.GetSymbolInfo(n, cancellationToken).Symbol)
            .FirstOrDefault(s => s is not null)
            ?? model.GetEnclosingSymbol(statement.SpanStart, cancellationToken)!;
        return new GeneralizedPattern(OneLine(text.ToString()), OneLine(statement.ToString()), symbol);

        void Collect(SyntaxNode node)
        {
            foreach (SyntaxNode child in node.ChildNodes())
            {
                if (child is ExpressionSyntax e && ValueSymbol(e) is { } value)
                {
                    edits.Add((e.Span, "$" + NameFor(value, e) + "$"));
                }
                else if (child is NameSyntax or MemberAccessExpressionSyntax && model.GetSymbolInfo(child, cancellationToken).Symbol is INamedTypeSymbol type
                    && child is not IdentifierNameSyntax { IsVar: true } && !IsInsideNameOf(child))
                {
                    edits.Add((child.Span, TypeNames.Of(type)));
                }
                else
                {
                    Collect(child);
                }
            }
        }

        ISymbol? ValueSymbol(ExpressionSyntax e)
        {
            if (e is not (IdentifierNameSyntax or MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression }))
            {
                return null;
            }

            ISymbol? s = model.GetSymbolInfo(e, cancellationToken).Symbol;
            bool value = s is ILocalSymbol or IParameterSymbol || (s is IFieldSymbol or IPropertySymbol && !s.IsStatic);
            return value && (e is IdentifierNameSyntax || ValueSymbol(((MemberAccessExpressionSyntax)e).Expression) is not null || ((MemberAccessExpressionSyntax)e).Expression is ThisExpressionSyntax)
                ? s
                : null;
        }

        string NameFor(ISymbol value, ExpressionSyntax e)
        {
            if (names.TryGetValue(value, out string? existing))
            {
                return existing;
            }

            string baseName = CompiledPattern.RightmostName(e) is { Length: > 0 } n ? char.ToLowerInvariant(n[0]) + n.Substring(1).TrimStart('_') : "x";
            baseName = baseName.TrimStart('_');
            string name = baseName.Length == 0 ? "x" : baseName;
            for (int i = 2; !taken.Add(name); i++)
            {
                name = baseName + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            names[value] = name;
            return name;
        }
    }

    private static bool IsInsideNameOf(SyntaxNode node) =>
        node.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => i.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" });

    /// <summary>The code on one line: comments dropped, each run of whitespace between tokens one space.</summary>
    private static string OneLine(string code)
    {
        PlaceholderCode swapped = PlaceholderCode.Create(code);
        StringBuilder line = new();
        SyntaxToken previous = default;
        foreach (SyntaxToken token in SyntaxFactory.ParseStatement(swapped.Code).DescendantTokens())
        {
            if (line.Length > 0 && (previous.HasTrailingTrivia || token.HasLeadingTrivia))
            {
                line.Append(' ');
            }

            line.Append(token.Text);
            previous = token;
        }

        return Regex.Replace(line.ToString(), CompiledPattern.PlaceholderPrefix + "([A-Za-z_][A-Za-z0-9_]*)", "$$$1$$");
    }
}
