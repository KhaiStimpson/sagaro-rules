using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Examples;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Testing;

/// <summary>
/// <c>sagaro-rules test</c>: checks every rule file each project loads (the problems the analyzer reports as SR9999)
/// and runs every effective rule's examples against the references of a project it applies to. When the examples need
/// the project's own code (an internal wrapper such as <c>IsBlank()</c>), they run again with that project's source.
/// </summary>
internal static class RuleTestRunner
{
    public static async Task<RuleTestReport> RunAsync(IReadOnlyList<Project> projects, CancellationToken cancellationToken)
    {
        Dictionary<string, (Rule Rule, Project Project, bool InScope)> rules = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, RuleProblem> problems = new(StringComparer.Ordinal);
        foreach (Project project in projects)
        {
            RuleLoadResult loaded = RuleLoader.Load(ProjectRules.FilesFor(project));
            foreach (RuleLoadError error in CompiledRuleSet.Create(loaded).Errors)
            {
                problems.TryAdd(error.Path + "|" + error.Line + "|" + error.Message, new RuleProblem(error.Path, error.Line, error.IsWarning, error.Message));
            }

            foreach (Rule rule in loaded.Rules)
            {
                bool inScope = CompiledScopeAppliesTo(rule, project);
                if (!rules.TryGetValue(rule.Path, out (Rule Rule, Project Project, bool InScope) existing) || (!existing.InScope && inScope))
                {
                    rules[rule.Path] = (rule, project, inScope);
                }
            }
        }

        List<RuleTestOutcome> outcomes = [];
        foreach ((Rule rule, Project project, _) in rules.Values.OrderBy(r => r.Rule.Id, StringComparer.Ordinal).ThenBy(r => r.Rule.Path, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            outcomes.Add(await RunRuleAsync(rule, project, cancellationToken).ConfigureAwait(false));
        }

        return new RuleTestReport(outcomes, [.. problems.Values.OrderBy(p => p.Path, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Line)]);
    }

    /// <summary>Runs one rule's examples against <paramref name="project"/> (references first, then with its source too).</summary>
    public static async Task<RuleTestOutcome> RunRuleAsync(Rule rule, Project project, CancellationToken cancellationToken)
    {
        Compilation? compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
        if (compilation is null)
        {
            return RuleTestOutcome.From(RuleExampleRunner.Run(rule, [], null, cancellationToken), project.Name);
        }

        // The project's implicit usings (obj/*.GlobalUsings.g.cs) apply to the examples too, as they do to its code.
        List<string> globalUsings = [];
        List<string> sources = [];
        foreach (Document document in project.Documents)
        {
            if (document.FilePath is not { } path)
            {
                continue;
            }

            bool isGlobalUsings = path.EndsWith(".GlobalUsings.g.cs", StringComparison.OrdinalIgnoreCase);
            if (isGlobalUsings || !SolutionScan.IsGenerated(path))
            {
                string text = (await document.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();
                (isGlobalUsings ? globalUsings : sources).Add(text);
            }
        }

        RuleExampleResult result = RuleExampleRunner.Run(rule, [.. compilation.References, compilation.ToMetadataReference()], globalUsings, cancellationToken);
        if (result.Passed || result.Skipped)
        {
            return RuleTestOutcome.From(result, project.Name);
        }

        RuleExampleResult withSource = RuleExampleRunner.Run(rule, compilation.References, [.. globalUsings, .. sources], cancellationToken);
        return RuleTestOutcome.From(withSource.Failures.Length < result.Failures.Length ? withSource : result, project.Name);
    }

    private static bool CompiledScopeAppliesTo(Rule rule, Project project) =>
        Sagaro.Rules.Core.Scoping.CompiledScope.Create(rule).AppliesToProject(project.AssemblyName);
}
