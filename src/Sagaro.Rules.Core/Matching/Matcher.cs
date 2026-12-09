using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Matching;

/// <summary>
/// Matches a pattern against a candidate node in three steps:
/// structural walk (placeholders bind), type constraints, then a semantic check that
/// speculatively binds the pattern at the candidate's position and compares symbols.
/// The semantic check is what makes <c>string.</c>, <c>String.</c>, <c>System.String.</c>
/// and <c>using static</c> forms all match the same rule.
/// </summary>
public static class Matcher
{
    public static MatchResult? TryMatch(CompiledPattern pattern, ExpressionSyntax candidate, SemanticModel model, CancellationToken cancellationToken)
    {
        Dictionary<string, ExpressionSyntax> bindings = [];
        if (!MatchRoot(pattern, candidate, bindings))
        {
            return null;
        }

        // Type constraints ($x:string$).
        foreach (KeyValuePair<string, ExpressionSyntax> pair in bindings)
        {
            Placeholder placeholder = pattern.Placeholders[pair.Key];
            if (placeholder.Type is null)
            {
                continue;
            }

            ITypeSymbol? expected = model.GetSpeculativeTypeInfo(candidate.SpanStart, SyntaxFactory.ParseTypeName(placeholder.Type), SpeculativeBindingOption.BindAsTypeOrNamespace).Type;
            ITypeSymbol? actual = model.GetTypeInfo(pair.Value, cancellationToken).Type;
            if (expected is null || actual is null || !SymbolEqualityComparer.Default.Equals(expected.OriginalDefinition, actual.OriginalDefinition))
            {
                return null;
            }
        }

        // Semantic check: does the pattern, with the bound code plugged in, mean the same symbol here?
        ISymbol? candidateSymbol = model.GetSymbolInfo(candidate, cancellationToken).Symbol;
        if (candidateSymbol is null)
        {
            return null;
        }

        ExpressionSyntax substituted = Substitute(pattern, bindings);
        SymbolInfo spec = model.GetSpeculativeSymbolInfo(candidate.SpanStart, substituted, SpeculativeBindingOption.BindAsExpression);
        ISymbol? patternSymbol = spec.Symbol ?? (spec.CandidateSymbols.Length == 1 ? spec.CandidateSymbols[0] : null);
        if (!SameSymbol(candidateSymbol, patternSymbol))
        {
            return null;
        }

        return new MatchResult(bindings.ToDictionary(p => pattern.Placeholders[p.Key].Name, p => p.Value));
    }

    /// <summary>The structural step alone (no semantics): placeholder name → bound code, or null when the shapes differ.</summary>
    internal static IReadOnlyDictionary<string, ExpressionSyntax>? TryMatchStructure(CompiledPattern pattern, ExpressionSyntax candidate)
    {
        Dictionary<string, ExpressionSyntax> bindings = [];
        return MatchRoot(pattern, candidate, bindings)
            ? bindings.ToDictionary(p => pattern.Placeholders[p.Key].Name, p => p.Value)
            : null;
    }

    /// <summary>Same declaration, ignoring generic construction and extension-method reduction.</summary>
    public static bool SameSymbol(ISymbol? a, ISymbol? b)
    {
        if (a is null || b is null)
        {
            return false;
        }

        return SymbolEqualityComparer.Default.Equals(Normalize(a), Normalize(b));

        static ISymbol Normalize(ISymbol s) => s is IMethodSymbol m ? (m.ReducedFrom ?? m).OriginalDefinition : s.OriginalDefinition;
    }

    /// <summary>Wraps complex expressions in parentheses so they are safe to splice anywhere.</summary>
    public static ExpressionSyntax Parenthesize(ExpressionSyntax expression)
    {
        ExpressionSyntax e = expression.WithoutTrivia();
        return e is IdentifierNameSyntax or GenericNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax
            or LiteralExpressionSyntax or ElementAccessExpressionSyntax or ThisExpressionSyntax or BaseExpressionSyntax
            or ParenthesizedExpressionSyntax or PredefinedTypeSyntax or ObjectCreationExpressionSyntax
            ? e
            : SyntaxFactory.ParenthesizedExpression(e);
    }

    /// <summary>Fills a template (<c>replace</c> or <c>message</c>) with bound code.</summary>
    public static string Fill(string template, MatchResult match) =>
        CompiledPattern.PlaceholderRegex.Replace(template, m =>
            match.Bindings.TryGetValue(m.Groups[1].Value, out ExpressionSyntax? bound) ? Parenthesize(bound).ToString() : m.Value);

    private static bool MatchRoot(CompiledPattern p, ExpressionSyntax candidate, Dictionary<string, ExpressionSyntax> bindings) => p.Kind switch
    {
        PatternRootKind.MemberAccess => MatchCallee(p, p.Root, candidate, bindings),
        PatternRootKind.Identifier => candidate is SimpleNameSyntax s && s.Identifier.ValueText == p.KeyName,
        _ => Match(p, p.Root, candidate, bindings),
    };

    private static bool Match(CompiledPattern p, SyntaxNode pat, SyntaxNode cand, Dictionary<string, ExpressionSyntax> bindings)
    {
        if (pat is IdentifierNameSyntax pid && p.IsPlaceholder(pid))
        {
            if (cand is not ExpressionSyntax ce)
            {
                return false;
            }

            string key = pid.Identifier.ValueText;
            if (bindings.TryGetValue(key, out ExpressionSyntax? existing))
            {
                return SyntaxFactory.AreEquivalent(existing, ce);
            }

            bindings[key] = ce;
            return true;
        }

        while (cand is ParenthesizedExpressionSyntax cp && pat is not ParenthesizedExpressionSyntax)
        {
            cand = cp.Expression;
        }

        switch (pat)
        {
            case InvocationExpressionSyntax pi:
                return cand is InvocationExpressionSyntax ci
                    && MatchCallee(p, pi.Expression, ci.Expression, bindings)
                    && MatchArguments(p, pi.ArgumentList.Arguments, ci.ArgumentList.Arguments, bindings);

            case ObjectCreationExpressionSyntax po:
                return cand is ObjectCreationExpressionSyntax co
                    && CompiledPattern.RightmostTypeName(po.Type) == CompiledPattern.RightmostTypeName(co.Type)
                    && MatchArguments(p, po.ArgumentList?.Arguments ?? default, co.ArgumentList?.Arguments ?? default, bindings);

            case MemberAccessExpressionSyntax pm:
                return cand is ExpressionSyntax ce2 && MatchCallee(p, pm, ce2, bindings);
        }

        if (pat.RawKind != cand.RawKind)
        {
            return false;
        }

        ChildSyntaxList pc = pat.ChildNodesAndTokens();
        ChildSyntaxList cc = cand.ChildNodesAndTokens();
        if (pc.Count != cc.Count)
        {
            return false;
        }

        for (int i = 0; i < pc.Count; i++)
        {
            if (pc[i].IsNode != cc[i].IsNode)
            {
                return false;
            }

            if (pc[i].IsNode)
            {
                if (!Match(p, pc[i].AsNode()!, cc[i].AsNode()!, bindings))
                {
                    return false;
                }
            }
            else if (pc[i].AsToken().ValueText != cc[i].AsToken().ValueText)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Matches the "callee" part (e.g. <c>string.IsNullOrWhiteSpace</c>) by name only. Receivers
    /// that are not placeholders are left to the semantic check, so <c>String.X</c>,
    /// <c>System.String.X</c> and a bare <c>X</c> under <c>using static</c> all pass here.
    /// </summary>
    private static bool MatchCallee(CompiledPattern p, ExpressionSyntax pat, ExpressionSyntax cand, Dictionary<string, ExpressionSyntax> bindings)
    {
        switch (pat)
        {
            case MemberAccessExpressionSyntax pm:
                bool receiverIsPlaceholder = pm.Expression is IdentifierNameSyntax rid && p.IsPlaceholder(rid);
                if (cand is MemberAccessExpressionSyntax cm)
                {
                    if (cm.Name.Identifier.ValueText != pm.Name.Identifier.ValueText)
                    {
                        return false;
                    }

                    return !receiverIsPlaceholder || Match(p, pm.Expression, cm.Expression, bindings);
                }

                if (cand is SimpleNameSyntax cs)
                {
                    // using static / implicit receiver: only valid when the pattern's receiver is a type.
                    return !receiverIsPlaceholder && cs.Identifier.ValueText == pm.Name.Identifier.ValueText;
                }

                return false;

            case SimpleNameSyntax ps when !(ps is IdentifierNameSyntax pid && p.IsPlaceholder(pid)):
                return CompiledPattern.RightmostName(cand) == ps.Identifier.ValueText;

            default:
                return Match(p, pat, cand, bindings);
        }
    }

    private static bool MatchArguments(CompiledPattern p, SeparatedSyntaxList<ArgumentSyntax> pat, SeparatedSyntaxList<ArgumentSyntax> cand, Dictionary<string, ExpressionSyntax> bindings)
    {
        if (pat.Count != cand.Count)
        {
            return false;
        }

        for (int i = 0; i < pat.Count; i++)
        {
            if (!cand[i].RefKindKeyword.IsKind(pat[i].RefKindKeyword.Kind()))
            {
                return false;
            }

            if (!Match(p, pat[i].Expression, cand[i].Expression, bindings))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The pattern with each placeholder replaced by the code it bound to.</summary>
    private static ExpressionSyntax Substitute(CompiledPattern p, Dictionary<string, ExpressionSyntax> bindings)
    {
        List<IdentifierNameSyntax> targets = p.Root.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Where(p.IsPlaceholder).ToList();
        return p.Root.ReplaceNodes(targets, (original, _) =>
            bindings.TryGetValue(original.Identifier.ValueText, out ExpressionSyntax? bound)
                ? Parenthesize(bound).WithTriviaFrom(original)
                : original);
    }
}
