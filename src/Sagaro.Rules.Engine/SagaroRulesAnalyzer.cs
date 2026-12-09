using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Engine;

/// <summary>
/// The one analyzer that runs every Sagaro rule. Rules are data (YAML in <c>.sagaro/rules/</c> folders,
/// passed in as AdditionalFiles), so adding or editing a rule needs no recompile and no IDE restart.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SagaroRulesAnalyzer : DiagnosticAnalyzer
{
    internal const string PropRuleId = "SagaroRules.RuleId";
    internal const string PropReplacement = "SagaroRules.Replacement";
    internal const string PropUsings = "SagaroRules.Usings";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        Descriptors.Pool.Add(Descriptors.ConfigError);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext start)
    {
        RuleLoadResult loaded = RuleLoader.Load(start.Options.AdditionalFiles, start.CancellationToken);
        List<RuleLoadError> loadErrors = [.. loaded.Errors];

        Dictionary<(PatternRootKind, string), List<CompiledPattern>> index = [];
        foreach (Rule rule in loaded.Rules)
        {
            PatternCompileResult compiled = CompiledPattern.Compile(rule);
            if (compiled.Error is not null)
            {
                loadErrors.Add(new RuleLoadError(rule.Path, $"{rule.Id}: {compiled.Error}"));
            }

            if (compiled.Pattern is not { } pattern)
            {
                continue;
            }

            (PatternRootKind, string) key = (pattern.Kind, pattern.KeyName);
            if (!index.TryGetValue(key, out List<CompiledPattern>? list))
            {
                index[key] = list = [];
            }

            list.Add(pattern);
        }

        if (index.Count > 0)
        {
            start.RegisterSyntaxNodeAction(
                ctx => AnalyzeNode(ctx, index),
                SyntaxKind.InvocationExpression,
                SyntaxKind.SimpleMemberAccessExpression,
                SyntaxKind.ObjectCreationExpression,
                SyntaxKind.IdentifierName);
        }

        if (loadErrors.Count > 0)
        {
            start.RegisterCompilationEndAction(end =>
            {
                foreach (RuleLoadError e in loadErrors)
                {
                    Location location = Location.Create(e.Path, new TextSpan(0, 0), new LinePositionSpan(LinePosition.Zero, LinePosition.Zero));
                    end.ReportDiagnostic(Diagnostic.Create(Descriptors.ConfigError, location, Path.GetFileName(e.Path), e.Message));
                }
            });
        }
    }

    private static void AnalyzeNode(SyntaxNodeAnalysisContext ctx, Dictionary<(PatternRootKind, string), List<CompiledPattern>> index)
    {
        ExpressionSyntax node = (ExpressionSyntax)ctx.Node;
        foreach ((PatternRootKind kind, string name) in CandidateKeys(node))
        {
            if (!index.TryGetValue((kind, name), out List<CompiledPattern>? patterns))
            {
                continue;
            }

            foreach (CompiledPattern pattern in patterns)
            {
                MatchResult? match = Matcher.TryMatch(pattern, node, ctx.SemanticModel, ctx.CancellationToken);
                if (match is not null)
                {
                    Report(ctx, node, pattern.Rule, match);
                }
            }
        }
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
            case MemberAccessExpressionSyntax ma when !IsInvoked(ma):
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

    private static void Report(SyntaxNodeAnalysisContext ctx, ExpressionSyntax node, Rule rule, MatchResult match)
    {
        if (!Descriptors.TryGetPoolDescriptor(rule.Id, out DiagnosticDescriptor? descriptor))
        {
            return;
        }

        ImmutableDictionary<string, string?>.Builder props = ImmutableDictionary.CreateBuilder<string, string?>();
        props[PropRuleId] = rule.Id;

        if (rule.IsReplaceRule)
        {
            string replacement = Matcher.Fill(rule.Replace!, match);

            // Self-reference guard: don't tell IsBlank() to call IsBlank().
            ExpressionSyntax replacementExpr = SyntaxFactory.ParseExpression(replacement);
            ISymbol? target = ctx.SemanticModel.GetSpeculativeSymbolInfo(node.SpanStart, replacementExpr, SpeculativeBindingOption.BindAsExpression).Symbol;
            ISymbol? enclosing = ctx.SemanticModel.GetEnclosingSymbol(node.SpanStart, ctx.CancellationToken);
            if (target is not null && Matcher.SameSymbol(target, enclosing))
            {
                return;
            }

            props[PropReplacement] = replacement;
            props[PropUsings] = string.Join(";", rule.Usings);
        }

        string message = rule.Message is { Length: > 0 } m ? Matcher.Fill(m, match) : rule.Title;
        message = $"{message} ({rule.Id}, {Path.GetFileName(rule.Path)})";

        ctx.ReportDiagnostic(Diagnostic.Create(
            descriptor,
            node.GetLocation(),
            rule.DiagnosticSeverity ?? DiagnosticSeverity.Warning,
            additionalLocations: null,
            properties: props.ToImmutable(),
            messageArgs: message));
    }
}
