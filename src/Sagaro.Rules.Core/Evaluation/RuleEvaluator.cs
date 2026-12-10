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
        HashSet<CompiledRule> active = [.. rules.Rules.Where(r => r.Scope.AppliesTo(path, projectAssemblyName))];
        return Analyze(rules, active, tree, model, projectAssemblyName, cancellationToken);
    }

    /// <summary>Like <see cref="Analyze(CompiledRuleSet, SyntaxTree, SemanticModel, string?, string?, CancellationToken)"/> but ignores scope (e.g. for rule examples).</summary>
    internal static ImmutableArray<RuleFinding> AnalyzeIgnoringScope(CompiledRuleSet rules, SyntaxTree tree, SemanticModel model, CancellationToken cancellationToken) =>
        Analyze(rules, [.. rules.Rules], tree, model, model.Compilation.AssemblyName, cancellationToken);

    private static ImmutableArray<RuleFinding> Analyze(
        CompiledRuleSet rules,
        HashSet<CompiledRule> active,
        SyntaxTree tree,
        SemanticModel model,
        string? projectAssemblyName,
        CancellationToken cancellationToken)
    {
        if (active.Count == 0)
        {
            return ImmutableArray<RuleFinding>.Empty;
        }

        List<CompiledRule> require = [.. rules.RequireRules.Where(active.Contains)];
        List<CompiledRule> forbid = [.. rules.ForbidRules.Where(active.Contains)];
        ForbidCheck? forbidCheck = forbid.Count > 0 ? new ForbidCheck(forbid, model, projectAssemblyName) : null;
        bool patterns = rules.Index.Count > 0;

        List<RuleFinding> findings = [];
        foreach (SyntaxNode node in tree.GetRoot(cancellationToken).DescendantNodes())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (patterns)
            {
                int first = findings.Count;
                foreach ((PatternRootKind kind, string name) in CandidateKeys(rules, node, model, cancellationToken))
                {
                    if (!rules.Index.TryGetValue((kind, name), out ImmutableArray<(CompiledRule Rule, CompiledPattern Pattern)> candidates))
                    {
                        continue;
                    }

                    foreach ((CompiledRule rule, CompiledPattern pattern) in candidates)
                    {
                        // A rule with several patterns reports a node once, for the first pattern that matches it.
                        if (active.Contains(rule) && !FoundSince(findings, first, rule) && Matcher.TryMatch(pattern, node, model, cancellationToken) is { } match
                            && ToFinding(rule, pattern, node, match, model, cancellationToken) is { } finding)
                        {
                            findings.Add(finding);
                        }
                    }
                }
            }

            if (require.Count > 0 && node is ClassDeclarationSyntax or MethodDeclarationSyntax)
            {
                foreach (CompiledRule rule in require)
                {
                    if (RequireCheck.Check(rule, (MemberDeclarationSyntax)node, model, cancellationToken) is { } finding)
                    {
                        findings.Add(finding);
                    }
                }
            }

            if (forbidCheck is not null && node is SimpleNameSyntax simpleName)
            {
                forbidCheck.Visit(simpleName, cancellationToken);
            }
        }

        if (forbidCheck is not null)
        {
            findings.AddRange(forbidCheck.Findings());
        }

        return findings.OrderBy(f => f.Span.Start).ToImmutableArray();
    }

    /// <summary>Cheap pre-filter: which (kind, name) index keys could this node match?</summary>
    private static IEnumerable<(PatternRootKind, string)> CandidateKeys(CompiledRuleSet rules, SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        switch (node)
        {
            case ImplicitObjectCreationExpressionSyntax when rules.HasObjectCreationPatterns:
                // new() has no type name to look at; these are rare, so ask the model.
                return model.GetTypeInfo(node, cancellationToken).Type is { } type ? [(PatternRootKind.ObjectCreation, type.Name)] : Array.Empty<(PatternRootKind, string)>();
            case ExpressionSyntax expression:
                return PatternKeys.ForExpression(expression).Distinct();
            case StatementSyntax statement when rules.HasStatementPatterns:
                return PatternKeys.ForStatement(statement);
            case AttributeSyntax attribute when rules.HasAttributePatterns:
                return AttributeKeys(rules, attribute, model, cancellationToken);
            default:
                return [];
        }
    }

    /// <summary>The attribute's name; when no pattern is filed under it (e.g. an alias), the bound attribute type's name.</summary>
    private static IEnumerable<(PatternRootKind, string)> AttributeKeys(CompiledRuleSet rules, AttributeSyntax attribute, SemanticModel model, CancellationToken cancellationToken)
    {
        string? key = PatternKeys.AttributeKey(attribute);
        if (key is not null && rules.Index.ContainsKey((PatternRootKind.Attribute, key)))
        {
            return [(PatternRootKind.Attribute, key)];
        }

        return model.GetSymbolInfo(attribute, cancellationToken).Symbol?.ContainingType is { } type && PatternKeys.AttributeKey(type.Name) != key
            ? [(PatternRootKind.Attribute, PatternKeys.AttributeKey(type.Name))]
            : [];
    }

    private static bool FoundSince(List<RuleFinding> findings, int first, CompiledRule rule)
    {
        for (int i = first; i < findings.Count; i++)
        {
            if (findings[i].Rule == rule.Rule)
            {
                return true;
            }
        }

        return false;
    }

    private static RuleFinding? ToFinding(CompiledRule compiled, CompiledPattern pattern, SyntaxNode node, MatchResult match, SemanticModel model, CancellationToken cancellationToken)
    {
        Rule rule = compiled.Rule;
        string? replacement = rule.IsReplaceRule ? Matcher.Fill(rule.Replace!, match) : null;

        // Where C# needs a constant, a literal can't become anything but another literal.
        if (node is ExpressionSyntax && ConstantContexts.RequiresConstant(node)
            && (pattern.Kind == PatternRootKind.Literal || (replacement is not null && SyntaxFactory.ParseExpression(replacement) is not LiteralExpressionSyntax)))
        {
            return null;
        }

        // Self-reference guard: don't tell IsBlank() to call IsBlank().
        if (replacement is not null && ReplacementExpression(node, replacement) is { } replacementExpr)
        {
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

    /// <summary>The expression a replacement evaluates (for a statement, the expression statement's expression).</summary>
    private static ExpressionSyntax? ReplacementExpression(SyntaxNode node, string replacement) => node switch
    {
        StatementSyntax => SyntaxFactory.ParseStatement(replacement) is ExpressionStatementSyntax es ? es.Expression : null,
        AttributeSyntax => null,
        _ => SyntaxFactory.ParseExpression(replacement),
    };
}
