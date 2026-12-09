using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Engine.Discovery;

/// <summary>
/// SR9000: "rules you didn't know you had". Flags extension methods that wrap another API
/// when call sites still use that API directly, and offers to create the rule.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DiscoveryAnalyzer : DiagnosticAnalyzer
{
    internal const string PropMatch = "SagaroRules.Suggest.Match";
    internal const string PropReplace = "SagaroRules.Suggest.Replace";
    internal const string PropUsings = "SagaroRules.Suggest.Usings";
    internal const string PropTitle = "SagaroRules.Suggest.Title";
    internal const string PropMessage = "SagaroRules.Suggest.Message";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.Suggestion);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            // Don't suggest a rule that already exists.
            ImmutableArray<Rule> existing = RuleLoader.Load(start.Options.AdditionalFiles, start.CancellationToken).Rules;
            start.RegisterSymbolAction(ctx => AnalyzeMethod(ctx, existing), SymbolKind.Method);
        });
    }

    private static void AnalyzeMethod(SymbolAnalysisContext ctx, ImmutableArray<Rule> existing)
    {
        IMethodSymbol method = (IMethodSymbol)ctx.Symbol;
        Wrapper? wrapper = WrapperDetector.TryDetect(method, ctx.Compilation, ctx.CancellationToken);
        if (wrapper is null)
        {
            return;
        }

        foreach (Rule r in existing)
        {
            if (r.Replace is { } rep && rep.Contains("." + method.Name + "("))
            {
                return;
            }
        }

        int count = WrapperDetector.CountDirectCalls(wrapper, ctx.Compilation, ctx.CancellationToken);
        if (count == 0)
        {
            return;
        }

        string title = $"Use {method.Name}() instead of {wrapper.WrappedDisplay}";
        ImmutableDictionary<string, string?>.Builder props = ImmutableDictionary.CreateBuilder<string, string?>();
        props[PropMatch] = wrapper.Match;
        props[PropReplace] = wrapper.Replace;
        props[PropUsings] = wrapper.Usings;
        props[PropTitle] = title;
        props[PropMessage] = $"Use {wrapper.Replace} instead of {wrapper.WrappedDisplay}";

        ctx.ReportDiagnostic(Diagnostic.Create(
            Descriptors.Suggestion,
            method.Locations[0],
            props.ToImmutable(),
            $"Sagaro Rules: {method.Name}() wraps {wrapper.WrappedDisplay}(), but {count} call site{(count == 1 ? "" : "s")} still call it directly. Create a rule?"));
    }
}
