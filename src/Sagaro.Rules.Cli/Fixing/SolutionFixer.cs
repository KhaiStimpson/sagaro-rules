using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Cli.Fixing;

/// <summary>
/// <c>fix-all</c>: applies every replace rule's fix with <see cref="RuleFixer"/> (one pass per document, each using
/// added once), repeating while nested matches remain. A suppressed finding is left alone, as in the IDE. Each document is fixed on its own fork of the solution.
/// </summary>
internal static class SolutionFixer
{
    private const int MaxPasses = 5;

    /// <summary>The fixes <paramref name="solution"/> (a snapshot of the workspace) needs; writes nothing.</summary>
    public static async Task<IReadOnlyList<FileFix>> FixAsync(LoadedWorkspace workspace, Solution solution, string? ruleId, CancellationToken cancellationToken)
    {
        List<FileFix> fixes = [];
        await foreach (DocumentFindings scanned in SolutionScan.RunAsync(workspace.ProjectsIn(solution), workspace.Rules.For, cancellationToken))
        {
            List<RuleFinding> fixable = [.. scanned.Findings.Where(f => IsWanted(f, ruleId) && !scanned.Suppressed.Contains(f))];
            if (fixable.Count == 0)
            {
                continue;
            }

            CompiledRuleSet rules = workspace.Rules.For(scanned.Project);
            Document document = scanned.Document;
            Dictionary<string, int> before = Count(fixable);
            for (int pass = 0; pass < MaxPasses && fixable.Count > 0; pass++)
            {
                document = await RuleFixer.ApplyAsync(document, fixable, cancellationToken);
                SemanticModel model = (await document.GetSemanticModelAsync(cancellationToken))!;
                ImmutableArray<RuleFinding> wanted = [.. RuleEvaluator.Analyze(rules, model.SyntaxTree, model, scanned.Project.AssemblyName, document.FilePath, cancellationToken).Where(f => IsWanted(f, ruleId))];
                ImmutableHashSet<RuleFinding> suppressed = Suppressions.In(wanted, model.Compilation);
                fixable = [.. wanted.Where(f => !suppressed.Contains(f))];
            }

            SourceText oldText = await scanned.Document.GetTextAsync(cancellationToken);
            SourceText newText = await document.GetTextAsync(cancellationToken);
            if (oldText.ContentEquals(newText))
            {
                continue;
            }

            Dictionary<string, int> after = Count(fixable);
            Dictionary<string, int> fixedByRule = before.ToDictionary(kv => kv.Key, kv => kv.Value - after.GetValueOrDefault(kv.Key), StringComparer.Ordinal);
            fixes.Add(new FileFix(scanned.Document.FilePath!, oldText, newText, fixedByRule));
        }

        return fixes;
    }

    /// <summary>Writes each fixed file back, keeping its encoding.</summary>
    public static void Write(IEnumerable<FileFix> fixes)
    {
        foreach (FileFix fix in fixes)
        {
            File.WriteAllText(fix.Path, fix.NewText.ToString(), fix.OldText.Encoding ?? new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }

    /// <summary>What <c>fix-all --format json</c> and the MCP <c>fix_all</c> tool answer; each file's diff only for a dry run.</summary>
    public static object ToJson(string root, IReadOnlyList<FileFix> fixes, bool dryRun) => new
    {
        dryRun,
        fixes = fixes.Sum(f => f.Total),
        files = fixes.Select(f => new
        {
            path = RepoPath.Relative(root, f.Path),
            byRule = f.FixedByRule,
            diff = dryRun ? UnifiedDiff.Create(RepoPath.Relative(root, f.Path), f.OldText.ToString(), f.NewText.ToString()) : null,
        }),
    };

    private static bool IsWanted(RuleFinding finding, string? ruleId) =>
        finding.Replacement is not null && (ruleId is null || string.Equals(finding.Rule.Id, ruleId, StringComparison.OrdinalIgnoreCase));

    private static Dictionary<string, int> Count(IEnumerable<RuleFinding> findings) =>
        findings.GroupBy(f => f.Rule.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
}
