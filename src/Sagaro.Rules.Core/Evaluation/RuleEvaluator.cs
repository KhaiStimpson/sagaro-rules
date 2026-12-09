using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>
/// Runs a <see cref="CompiledRuleSet"/> over one syntax tree. The analyzer, CLI, PR bot, preview and examples runner all
/// call this, so they agree on every finding.
/// </summary>
public static class RuleEvaluator
{
    /// <summary>
    /// Every finding in <paramref name="tree"/>, in source order. Rules whose scope excludes the file or project are skipped.
    /// </summary>
    /// <param name="rules">The compiled rules.</param>
    /// <param name="tree">The tree to analyze.</param>
    /// <param name="model">The semantic model for <paramref name="tree"/>.</param>
    /// <param name="projectAssemblyName">The project's assembly name, for <c>scope.projects</c>.</param>
    /// <param name="filePath">The file's path in the same terms as the rule files' paths (absolute, or relative to the same root); defaults to <see cref="SyntaxTree.FilePath"/>.</param>
    /// <param name="cancellationToken">Cancels the walk.</param>
    public static ImmutableArray<RuleFinding> Analyze(
        CompiledRuleSet rules,
        SyntaxTree tree,
        SemanticModel model,
        string? projectAssemblyName,
        string? filePath,
        CancellationToken cancellationToken)
    {
        string? path = filePath ?? tree.FilePath;
        HashSet<CompiledRule> active = [.. rules.Rules.Where(r => r.Pattern is not null && r.Scope.AppliesTo(path, projectAssemblyName))];
        return Analyze(rules, active, tree, model, cancellationToken);
    }

    /// <summary>Like <see cref="Analyze(CompiledRuleSet, SyntaxTree, SemanticModel, string?, string?, CancellationToken)"/> but ignores scope (e.g. for rule examples).</summary>
    internal static ImmutableArray<RuleFinding> AnalyzeIgnoringScope(CompiledRuleSet rules, SyntaxTree tree, SemanticModel model, CancellationToken cancellationToken) =>
        Analyze(rules, [.. rules.Rules.Where(r => r.Pattern is not null)], tree, model, cancellationToken);

    private static ImmutableArray<RuleFinding> Analyze(CompiledRuleSet rules, HashSet<CompiledRule> active, SyntaxTree tree, SemanticModel model, CancellationToken cancellationToken)
    {
        if (active.Count == 0)
        {
            return ImmutableArray<RuleFinding>.Empty;
        }

        ImmutableArray<RuleFinding>.Builder findings = ImmutableArray.CreateBuilder<RuleFinding>();
        foreach (SyntaxNode node in tree.GetRoot(cancellationToken).DescendantNodes())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (node is not ExpressionSyntax expression)
            {
                continue;
            }

            foreach ((PatternRootKind kind, string name) in CandidateKeys(expression))
            {
                if (!rules.Index.TryGetValue((kind, name), out ImmutableArray<CompiledRule> candidates))
                {
                    continue;
                }

                foreach (CompiledRule rule in candidates)
                {
                    if (!active.Contains(rule))
                    {
                        continue;
                    }

                    MatchResult? match = Matcher.TryMatch(rule.Pattern!, expression, model, cancellationToken);
                    if (match is not null && ToFinding(rule, expression, match, model, cancellationToken) is { } finding)
                    {
                        findings.Add(finding);
                    }
                }
            }
        }

        return findings.ToImmutable();
    }

    /// <summary>Cheap pre-filter: which (kind, name) index keys could this node match?</summary>
    private static IEnumerable<(PatternRootKind, string)> CandidateKeys(ExpressionSyntax node)
    {
        switch (node)
        {
            case InvocationExpressionSyntax inv when CompiledPattern.RightmostName(inv.Expression) is { } n:
                yield return (PatternRootKind.Invocation, n);
                break;
            case ObjectCreationExpressionSyntax oc when CompiledPattern.RightmostTypeName(oc.Type) is { } t:
                yield return (PatternRootKind.ObjectCreation, t);
                break;
            case MemberAccessExpressionSyntax ma when ma.IsKind(SyntaxKind.SimpleMemberAccessExpression) && !IsInvoked(ma):
                yield return (PatternRootKind.MemberAccess, ma.Name.Identifier.ValueText);
                break;
            case IdentifierNameSyntax id when !IsInvoked(id) && !IsNameOfMemberAccess(id) && id.Parent is not QualifiedNameSyntax:
                yield return (PatternRootKind.MemberAccess, id.Identifier.ValueText); // e.g. Now under `using static System.DateTime`
                yield return (PatternRootKind.Identifier, id.Identifier.ValueText);
                break;
        }
    }

    private static bool IsInvoked(ExpressionSyntax e) => e.Parent is InvocationExpressionSyntax inv && inv.Expression == e;

    private static bool IsNameOfMemberAccess(IdentifierNameSyntax id) => id.Parent is MemberAccessExpressionSyntax ma && ma.Name == id;

    private static RuleFinding? ToFinding(CompiledRule compiled, ExpressionSyntax node, MatchResult match, SemanticModel model, CancellationToken cancellationToken)
    {
        Rule rule = compiled.Rule;
        string? replacement = null;
        if (rule.IsReplaceRule)
        {
            replacement = Matcher.Fill(rule.Replace!, match);

            // Self-reference guard: don't tell IsBlank() to call IsBlank().
            ExpressionSyntax replacementExpr = SyntaxFactory.ParseExpression(replacement);
            ISymbol? target = model.GetSpeculativeSymbolInfo(node.SpanStart, replacementExpr, SpeculativeBindingOption.BindAsExpression).Symbol;
            ISymbol? enclosing = model.GetEnclosingSymbol(node.SpanStart, cancellationToken);
            if (target is not null && Matcher.SameSymbol(target, enclosing))
            {
                return null;
            }
        }

        string message = rule.Message is { Length: > 0 } m ? Matcher.Fill(m, match) : rule.Title;
        return new RuleFinding(rule, node, message, replacement, replacement is null ? ImmutableArray<string>.Empty : rule.Usings.ToImmutableArray());
    }
}
