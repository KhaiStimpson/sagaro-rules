using System.Collections.Immutable;
using Sagaro.Rules.Engine.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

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
            var existing = RuleLoader.Load(start.Options.AdditionalFiles, start.CancellationToken, new());
            start.RegisterSymbolAction(ctx =>
            {
                var method = (IMethodSymbol)ctx.Symbol;
                var wrapper = WrapperDetector.TryDetect(method, ctx.Compilation, ctx.CancellationToken);
                if (wrapper is null) return;
                foreach (var r in existing)
                    if (r.Replace is { } rep && rep.Contains("." + method.Name + "(")) return;

                var count = WrapperDetector.CountDirectCalls(wrapper, ctx.Compilation, ctx.CancellationToken);
                if (count == 0) return;

                var title = $"Use {method.Name}() instead of {wrapper.WrappedDisplay}";
                var props = ImmutableDictionary.CreateBuilder<string, string?>();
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
            }, SymbolKind.Method);
        });
    }
}
