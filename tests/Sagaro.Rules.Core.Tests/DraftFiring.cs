using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

/// <summary>Runs a drafted rule (from inference or discovery) the way the analyzer would, to check it really fires.</summary>
internal static class DraftFiring
{
    public static void ShouldCompile(this RuleDraft draft) =>
        CompiledPattern.Compile(new Rule { Id = "SR0001", Match = draft.Match, Replace = draft.Replace }).Error.ShouldBeNull();

    /// <summary>The draft's findings in <paramref name="tree"/> (the draft becomes rule SR0001).</summary>
    public static ImmutableArray<RuleFinding> FindingsIn(this RuleDraft draft, SyntaxTree tree, SemanticModel model)
    {
        CompiledRuleSet set = CompiledRuleSet.Create([new RuleFile(TestPaths.RepoRules + "SR0001-draft.yaml", RuleFileWriter.Render("SR0001", draft))]);
        set.Errors.ShouldBeEmpty();
        return RuleEvaluator.Analyze(set, tree, model, projectAssemblyName: null, filePath: null, CancellationToken.None);
    }

    /// <summary>The draft's findings across every document of <paramref name="solution"/>.</summary>
    public static async Task<IReadOnlyList<RuleFinding>> FindingsInAsync(this RuleDraft draft, Solution solution)
    {
        List<RuleFinding> findings = [];
        foreach (Document document in solution.Projects.SelectMany(p => p.Documents))
        {
            SemanticModel model = (await document.GetSemanticModelAsync().ConfigureAwait(false))!;
            findings.AddRange(draft.FindingsIn(model.SyntaxTree, model));
        }

        return findings;
    }
}
