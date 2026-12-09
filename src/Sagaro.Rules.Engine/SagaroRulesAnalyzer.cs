using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Sagaro.Rules.Engine.Matching;
using Sagaro.Rules.Engine.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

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
        var loadErrors = new List<RuleLoadError>();
        var rules = RuleLoader.Load(start.Options.AdditionalFiles, start.CancellationToken, loadErrors);

        var index = new Dictionary<(PatternRootKind, string), List<CompiledPattern>>();
        foreach (var rule in rules)
        {
            var errors = new List<string>();
            var pattern = CompiledPattern.Compile(rule, errors);
            loadErrors.AddRange(errors.Select(e => new RuleLoadError(rule.Path, $"{rule.Id}: {e}")));
            if (pattern is null) continue;

            var key = (pattern.Kind, pattern.KeyName);
            if (!index.TryGetValue(key, out var list)) index[key] = list = new List<CompiledPattern>();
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
                foreach (var e in loadErrors)
                {
                    var location = Location.Create(e.Path, new TextSpan(0, 0), new LinePositionSpan(LinePosition.Zero, LinePosition.Zero));
                    end.ReportDiagnostic(Diagnostic.Create(Descriptors.ConfigError, location, System.IO.Path.GetFileName(e.Path), e.Message));
                }
            });
        }
    }

    private static void AnalyzeNode(SyntaxNodeAnalysisContext ctx, Dictionary<(PatternRootKind, string), List<CompiledPattern>> index)
    {
        var node = (ExpressionSyntax)ctx.Node;
        foreach (var (kind, name) in CandidateKeys(node))
        {
            if (!index.TryGetValue((kind, name), out var patterns)) continue;
            foreach (var pattern in patterns)
            {
                var match = Matcher.TryMatch(pattern, node, ctx.SemanticModel, ctx.CancellationToken);
                if (match is null) continue;
                Report(ctx, node, pattern.Rule, match);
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
        if (!Descriptors.TryGetPoolDescriptor(rule.Id, out var descriptor)) return;

        var props = ImmutableDictionary.CreateBuilder<string, string?>();
        props[PropRuleId] = rule.Id;

        if (rule.IsReplaceRule)
        {
            var replacement = Matcher.Fill(rule.Replace!, match);

            // Self-reference guard: don't tell IsBlank() to call IsBlank().
            var replacementExpr = SyntaxFactory.ParseExpression(replacement);
            var target = ctx.SemanticModel.GetSpeculativeSymbolInfo(node.SpanStart, replacementExpr, SpeculativeBindingOption.BindAsExpression).Symbol;
            var enclosing = ctx.SemanticModel.GetEnclosingSymbol(node.SpanStart, ctx.CancellationToken);
            if (target is not null && Matcher.SameSymbol(target, enclosing)) return;

            props[PropReplacement] = replacement;
            props[PropUsings] = string.Join(";", rule.Usings);
        }

        var message = rule.Message is { Length: > 0 } m ? Matcher.Fill(m, match) : rule.Title;
        message = $"{message} ({rule.Id}, {System.IO.Path.GetFileName(rule.Path)})";

        ctx.ReportDiagnostic(Diagnostic.Create(
            descriptor,
            node.GetLocation(),
            rule.DiagnosticSeverity ?? DiagnosticSeverity.Warning,
            additionalLocations: null,
            properties: props.ToImmutable(),
            messageArgs: message));
    }
}
