using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Engine.Discovery;

/// <summary>
/// SR9000: "rules you didn't know you had". Flags extension methods that wrap another API when call sites still
/// use that API directly (offering to create the rule), and wrappers that drop the API's nullability attributes
/// (offering to copy them). Suggestions listed in <c>.sagaro/dismissed.yaml</c> are not reported.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DiscoveryAnalyzer : DiagnosticAnalyzer
{
    internal const string PropMatch = "SagaroRules.Suggest.Match";
    internal const string PropReplace = "SagaroRules.Suggest.Replace";
    internal const string PropUsings = "SagaroRules.Suggest.Usings";
    internal const string PropTitle = "SagaroRules.Suggest.Title";
    internal const string PropMessage = "SagaroRules.Suggest.Message";
    internal const string PropSuggestionId = "SagaroRules.Suggest.Id";

    /// <summary>Missing attributes, one per line: <c>parameter</c> (empty for the return value), tab, attribute text.</summary>
    internal const string PropNullability = "SagaroRules.Suggest.Nullability";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.Suggestion);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            // Don't suggest a rule that already exists, or one the team has dismissed.
            ImmutableArray<RuleFile> files = RuleLoader.ReadRuleFiles(start.Options.AdditionalFiles, start.Options.AnalyzerConfigOptionsProvider, start.CancellationToken);
            ImmutableArray<Rule> existing = CompiledRuleSetCache.GetOrCreate(files).Rules.Select(r => r.Rule).ToImmutableArray();
            ImmutableHashSet<string> dismissed = DismissalFile.LoadIds(start.Options.AdditionalFiles, start.Options.AnalyzerConfigOptionsProvider, start.CancellationToken);
            start.RegisterSymbolAction(ctx => AnalyzeMethod(ctx, existing, dismissed), SymbolKind.Method);
        });
    }

    private static void AnalyzeMethod(SymbolAnalysisContext ctx, ImmutableArray<Rule> existing, ImmutableHashSet<string> dismissed)
    {
        IMethodSymbol method = (IMethodSymbol)ctx.Symbol;
        Wrapper? wrapper = WrapperDetector.TryDetect(method, ctx.Compilation, ctx.CancellationToken);
        if (wrapper is null)
        {
            return;
        }

        IReadOnlyList<NullabilityGap> gaps = WrapperNullability.FindGaps(wrapper);
        if (gaps.Count > 0 && dismissed.Contains(SuggestionFingerprint.ForWrapperNullability(wrapper)))
        {
            gaps = [];
        }

        string unusedId = SuggestionFingerprint.ForUnusedWrapper(wrapper);
        int count = SuggestionCoverage.CoversWrapper(existing, wrapper) || dismissed.Contains(unusedId)
            ? 0
            : WrapperDetector.CountDirectCalls(wrapper, ctx.Compilation, ctx.CancellationToken);

        ImmutableDictionary<string, string?>.Builder props = ImmutableDictionary.CreateBuilder<string, string?>();
        if (gaps.Count > 0)
        {
            props[PropNullability] = string.Join("\n", gaps.Select(g => (g.ParameterName ?? "") + "\t" + g.AttributeText));
        }

        string message;
        if (count > 0)
        {
            RuleDraft draft = wrapper.ToDraft(WrapperMessages.UnusedWrapperOrigin);
            props[PropSuggestionId] = unusedId;
            props[PropMatch] = draft.Match;
            props[PropReplace] = draft.Replace;
            props[PropUsings] = wrapper.Usings;
            props[PropTitle] = draft.Title;
            props[PropMessage] = draft.Message;
            message = $"Sagaro Rules: {WrapperMessages.Bypassed(wrapper, count)} still {(count == 1 ? "calls" : "call")} it directly. Create a rule?"
                + (gaps.Count == 0 ? "" : $" First copy {WrapperMessages.CopyList(gaps)}, or the rewritten calls will get nullable warnings (CS8604).");
        }
        else if (gaps.Count > 0)
        {
            props[PropSuggestionId] = SuggestionFingerprint.ForWrapperNullability(wrapper);
            message = $"Sagaro Rules: {WrapperMessages.Missing(wrapper, gaps)} {WrapperMessages.Consequence(wrapper)} Copy the attribute{(gaps.Count == 1 ? "" : "s")}?";
        }
        else
        {
            return;
        }

        ctx.ReportDiagnostic(Diagnostic.Create(Descriptors.Suggestion, method.Locations[0], props.ToImmutable(), message));
    }
}
