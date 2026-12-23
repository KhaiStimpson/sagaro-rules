using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Baselines;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Engine;

/// <summary>
/// The one analyzer that runs every Sagaro rule. Rules are data (YAML in <c>.sagaro/rules/</c> folders,
/// passed in as AdditionalFiles), so adding or editing a rule needs no recompile and no IDE restart.
/// The work happens in Core (<see cref="RuleEvaluator"/>); this class only reports.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SagaroRulesAnalyzer : DiagnosticAnalyzer
{
    internal const string PropRuleId = "SagaroRules.RuleId";
    internal const string PropReplacement = "SagaroRules.Replacement";
    internal const string PropUsings = "SagaroRules.Usings";
    internal const string PropAddAttributes = "SagaroRules.AddAttributes";
    internal const string PropBaselined = "SagaroRules.Baselined";

    /// <summary>Per-rule descriptors (title, severity, help link), made once per compiled rule set.</summary>
    private static readonly ConditionalWeakTable<CompiledRuleSet, Dictionary<Rule, RuleDescriptors>> DescriptorsByRuleSet = new();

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
        ImmutableArray<RuleFile> files = RuleLoader.ReadRuleFiles(start.Options.AdditionalFiles, start.Options.AnalyzerConfigOptionsProvider, start.CancellationToken);
        if (files.IsEmpty)
        {
            return;
        }

        CompiledRuleSet rules = CompiledRuleSetCache.GetOrCreate(files);
        Dictionary<Rule, RuleDescriptors> descriptors = DescriptorsByRuleSet.GetValue(rules, CreateDescriptors);
        string? assemblyName = start.Compilation.AssemblyName;
        BaselineSet baselines = BaselineSet.FromAdditionalFiles(start.Options.AdditionalFiles, start.Options.AnalyzerConfigOptionsProvider, start.CancellationToken);

        if (descriptors.Count > 0)
        {
            start.RegisterSemanticModelAction(ctx =>
            {
                ImmutableArray<RuleFinding> findings = RuleEvaluator.Analyze(rules, ctx.SemanticModel.SyntaxTree, ctx.SemanticModel, assemblyName, filePath: null, ctx.CancellationToken);
                ImmutableHashSet<RuleFinding> baselined = baselines.Baselined(findings, ctx.SemanticModel.SyntaxTree.FilePath);
                foreach (RuleFinding finding in findings)
                {
                    ctx.ReportDiagnostic(ToDiagnostic(finding, descriptors[finding.Rule], baselined.Contains(finding)));
                }
            });
        }

        ImmutableArray<RuleLoadError> errors = rules.Errors.AddRange(rules.ErrorsIn(start.Compilation));
        if (errors.Length > 0)
        {
            start.RegisterCompilationEndAction(end =>
            {
                foreach (RuleLoadError e in errors)
                {
                    Location location = Location.Create(e.Path, e.Span, e.LineSpan);
                    end.ReportDiagnostic(Diagnostic.Create(Descriptors.ConfigError, location, RulePaths.FileName(e.Path), e.Message));
                }
            });
        }
    }

    /// <summary>
    /// Roslyn descriptors are fixed per id, so each rule gets its own descriptor with the pool id it claims,
    /// its title, its severity as the default, and its help link.
    /// </summary>
    private static Dictionary<Rule, RuleDescriptors> CreateDescriptors(CompiledRuleSet rules)
    {
        Dictionary<Rule, RuleDescriptors> descriptors = [];
        foreach (CompiledRule compiled in rules.Rules)
        {
            Rule rule = compiled.Rule;
            if (!Descriptors.TryGetPoolDescriptor(rule.Id, out DiagnosticDescriptor? pool))
            {
                continue;
            }

            // WarningsAsErrors and .editorconfig severities replace whatever severity a finding is reported with, hidden
            // included, unless its descriptor is tagged NotConfigurable. Without the tag, raising a rule cancels its baseline.
            descriptors[rule] = new RuleDescriptors(
                Create(rule.DiagnosticSeverity ?? DiagnosticSeverity.Warning),
                Create(DiagnosticSeverity.Hidden, WellKnownDiagnosticTags.NotConfigurable));

            DiagnosticDescriptor Create(DiagnosticSeverity severity, params string[] tags) => new(
                pool.Id,
                rule.Title,
                "{0}",
                Descriptors.Category,
                severity,
                isEnabledByDefault: true,
                helpLinkUri: rule.HelpUrl ?? RuleIds.DefaultHelpUrl(rule.Id),
                customTags: tags);
        }

        return descriptors;
    }

    /// <summary>A baselined finding (<c>.sagaro/baseline/</c>) is reported as hidden, whatever the project's settings; new ones keep the rule's severity.</summary>
    private static Diagnostic ToDiagnostic(RuleFinding finding, RuleDescriptors descriptors, bool baselined)
    {
        ImmutableDictionary<string, string?>.Builder props = ImmutableDictionary.CreateBuilder<string, string?>();
        props[PropRuleId] = finding.Rule.Id;
        if (finding.Replacement is not null)
        {
            props[PropReplacement] = finding.Replacement;
            props[PropUsings] = string.Join(";", finding.Usings);
        }

        if (!finding.AttributesToAdd.IsEmpty)
        {
            props[PropAddAttributes] = string.Join(";", finding.AttributesToAdd);
        }

        if (baselined)
        {
            props[PropBaselined] = "true";
        }

        return Diagnostic.Create(baselined ? descriptors.Baselined : descriptors.New, finding.Location, props.ToImmutable(), finding.DisplayMessage);
    }

    /// <summary>What a rule's findings are reported with: the new ones, and the ones a baseline records.</summary>
    private sealed class RuleDescriptors(DiagnosticDescriptor @new, DiagnosticDescriptor baselined)
    {
        public DiagnosticDescriptor New { get; } = @new;

        public DiagnosticDescriptor Baselined { get; } = baselined;
    }
}
