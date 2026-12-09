using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Baselines;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Baselines;

/// <summary>
/// Today's violations as baseline entries (fingerprinted exactly as the analyzer does, relative to the repo root), and
/// reading and writing <c>&lt;root&gt;/.sagaro/baseline/&lt;id&gt;.json</c>.
/// </summary>
internal static class BaselineService
{
    /// <summary>Every effective rule (by id) and its current violations.</summary>
    public static async Task<IReadOnlyDictionary<string, RuleViolations>> CollectAsync(LoadedWorkspace workspace, Solution solution, CancellationToken cancellationToken)
    {
        Dictionary<string, RuleViolations> byRule = new(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<Project> projects = workspace.ProjectsIn(solution);
        foreach (Project project in projects)
        {
            foreach (CompiledRule rule in ProjectRules.For(project).Rules)
            {
                byRule.TryAdd(rule.Rule.Id, new RuleViolations(rule.Rule));
            }
        }

        await foreach (DocumentFindings scanned in SolutionScan.RunAsync(projects, ProjectRules.For, cancellationToken).ConfigureAwait(false))
        {
            if (scanned.Findings.IsEmpty)
            {
                continue;
            }

            string relative = RepoPath.Relative(workspace.Root, scanned.Document.FilePath!);
            foreach (FingerprintedFinding fingerprinted in BaselineFingerprint.ForFile(scanned.Findings, relative))
            {
                byRule[fingerprinted.Finding.Rule.Id].Entries.Add(fingerprinted.Entry);
            }
        }

        return byRule;
    }

    public static string PathFor(string root, string ruleId) => BaselineFile.PathFor(root, ruleId);

    /// <summary>The baseline on disk for <paramref name="ruleId"/>, null when there is none, or the parse error.</summary>
    public static (Baseline? Baseline, string? Error) Read(string root, string ruleId)
    {
        string path = PathFor(root, ruleId);
        if (!File.Exists(path))
        {
            return (null, null);
        }

        BaselineParseResult parsed = BaselineFile.Parse(File.ReadAllText(path), ruleId);
        return (parsed.Baseline, parsed.Error is null ? null : $"{path}: {parsed.Error}");
    }

    /// <summary>Every baseline file at the root, by rule id.</summary>
    public static IReadOnlyList<string> RuleIdsWithBaselines(string root)
    {
        string folder = Path.Combine(root, ".sagaro", "baseline");
        return Directory.Exists(folder)
            ? [.. Directory.GetFiles(folder, "*.json").Select(f => RuleIds.Normalize(Path.GetFileNameWithoutExtension(f))).Order(StringComparer.Ordinal)]
            : [];
    }

    public static string Write(string root, Baseline baseline)
    {
        string path = PathFor(root, baseline.RuleId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, BaselineFile.Render(baseline));
        return path;
    }
}
