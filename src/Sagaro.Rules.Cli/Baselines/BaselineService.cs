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
    public static Task<IReadOnlyDictionary<string, RuleViolations>> CollectAsync(LoadedWorkspace workspace, Solution solution, CancellationToken cancellationToken) =>
        CollectAsync(workspace, solution, rule => TargetFor(workspace, rule, forceStore: false).Root, cancellationToken);

    /// <summary>As above, with each rule's entries relative to <paramref name="rootFor"/> (the folder its baseline is relative to).</summary>
    public static async Task<IReadOnlyDictionary<string, RuleViolations>> CollectAsync(LoadedWorkspace workspace, Solution solution, Func<Rule, string> rootFor, CancellationToken cancellationToken)
    {
        Dictionary<string, RuleViolations> byRule = new(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<Project> projects = workspace.ProjectsIn(solution);
        foreach (Project project in projects)
        {
            foreach (CompiledRule rule in workspace.Rules.For(project).Rules)
            {
                byRule.TryAdd(rule.Rule.Id, new RuleViolations(rule.Rule));
            }
        }

        await foreach (DocumentFindings scanned in SolutionScan.RunAsync(projects, workspace.Rules.For, cancellationToken).ConfigureAwait(false))
        {
            if (scanned.Findings.IsEmpty)
            {
                continue;
            }

            foreach (IGrouping<string, RuleFinding> byRoot in scanned.Findings.GroupBy(f => rootFor(f.Rule), StringComparer.OrdinalIgnoreCase))
            {
                string relative = RepoPath.Relative(byRoot.Key, scanned.Document.FilePath!);
                foreach (FingerprintedFinding fingerprinted in BaselineFingerprint.ForFile(byRoot, relative))
                {
                    byRule[fingerprinted.Finding.Rule.Id].Entries.Add(fingerprinted.Entry);
                }
            }
        }

        return byRule;
    }

    public static string PathFor(string root, string ruleId) => BaselineFile.PathFor(root, ruleId);

    /// <summary>
    /// Where a rule's baseline goes: the store's <c>repos/&lt;key&gt;/baseline/</c> for a store rule (or any rule with
    /// <paramref name="forceStore"/>), relative to the repo root; else the repo's <c>.sagaro/baseline/</c>.
    /// </summary>
    public static BaselineTarget TargetFor(LoadedWorkspace workspace, Rule rule, bool forceStore)
    {
        if ((rule.IsFromStore || forceStore) && workspace.Rules.Store is { } store && workspace.Rules.Repo is { } repo)
        {
            return new BaselineTarget(repo.Root, store.Layout.BaselineFile(repo.Key, RuleIds.Normalize(rule.Id)), InStore: true);
        }

        return new BaselineTarget(workspace.Root, PathFor(workspace.Root, RuleIds.Normalize(rule.Id)), InStore: false);
    }

    /// <summary>Every baseline file (repo and store), by rule id; a rule can have one of each.</summary>
    public static IReadOnlyList<(string RuleId, BaselineTarget Target)> AllBaselines(LoadedWorkspace workspace)
    {
        List<(string, BaselineTarget)> all = [.. RuleIdsWithBaselines(workspace.Root).Select(id => (id, new BaselineTarget(workspace.Root, PathFor(workspace.Root, id), InStore: false)))];
        if (workspace.Rules.Store is { } store && workspace.Rules.Repo is { } repo && Directory.Exists(store.Layout.BaselineFolder(repo.Key)))
        {
            all.AddRange(Directory.GetFiles(store.Layout.BaselineFolder(repo.Key), "*.json")
                .Select(f => RuleIds.Normalize(Path.GetFileNameWithoutExtension(f)))
                .Order(StringComparer.Ordinal)
                .Select(id => (id, new BaselineTarget(repo.Root, store.Layout.BaselineFile(repo.Key, id), InStore: true))));
        }

        return all;
    }

    /// <summary>Every baseline the analyzer would see for this workspace (repo and store, merged).</summary>
    public static BaselineSet Load(LoadedWorkspace workspace) =>
        BaselineSet.CreateFromBaselines(AllBaselines(workspace)
            .Where(b => File.Exists(b.Target.File))
            .Select(b => new RuleFile(b.Target.File, File.ReadAllText(b.Target.File), layer: null, b.Target.InStore ? b.Target.Root : null)));

    /// <summary>The baseline at <paramref name="target"/>, null when there is none, or the parse error.</summary>
    public static (Baseline? Baseline, string? Error) Read(BaselineTarget target, string ruleId)
    {
        if (!File.Exists(target.File))
        {
            return (null, null);
        }

        BaselineParseResult parsed = BaselineFile.Parse(File.ReadAllText(target.File), ruleId);
        return (parsed.Baseline, parsed.Error is null ? null : $"{target.File}: {parsed.Error}");
    }

    public static string Write(BaselineTarget target, Baseline baseline)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target.File)!);
        File.WriteAllText(target.File, BaselineFile.Render(baseline));
        return target.File;
    }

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

/// <summary>A baseline file and the folder its entries' paths are relative to.</summary>
internal sealed record BaselineTarget(string Root, string File, bool InStore)
{
    /// <summary>For a store file: its path from the store folder (<c>repos/github.com/o/r/baseline/SR4001.json</c>).</summary>
    public string Display => InStore && File.Replace('\\', '/').LastIndexOf("/repos/", StringComparison.OrdinalIgnoreCase) is int i and >= 0
        ? File.Replace('\\', '/')[(i + 1)..]
        : System.IO.Path.GetFileName(File);
}
