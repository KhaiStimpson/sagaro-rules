using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Finds rule files and resolves layering. Every file has a layer (<see cref="RuleLayer"/>, docs/store.md): global,
/// user repo and user project in the user store, then repo and project in the repo. When two layers define the same
/// id, the higher layer wins, so the repo overrides the store; among in-repo files the deepest <c>.sagaro</c> folder
/// wins (a project's <c>.sagaro/rules/</c> overrides <c>src</c>'s, which overrides the root's). A file loaded without a layer gets one from its path: a <c>.sagaro/rules/</c> folder at the shallowest depth
/// is the repo layer, deeper ones are project layers. A winning file that is broken (or claims an id another file at
/// its layer also claims) switches the id off. A store rule that is the same rule as an in-repo rule is skipped.
/// </summary>
public static class RuleLoader
{
    /// <summary>Above every store layer's precedence: in-repo files rank from here by folder depth.</summary>
    private const int InRepoRankBase = 100;

    public static bool IsRuleFile(string path)
    {
        string p = path.Replace('\\', '/');
        return (p.IndexOf("/.sagaro/rules/", StringComparison.OrdinalIgnoreCase) >= 0 || p.StartsWith(".sagaro/rules/", StringComparison.OrdinalIgnoreCase))
            && IsYaml(p);
    }

    /// <summary>A <c>.yaml</c> or <c>.yml</c> file.</summary>
    public static bool IsYaml(string path) =>
        path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase);

    /// <summary>The rule files among a project's AdditionalFiles, in order (no metadata: layers come from the paths).</summary>
    public static ImmutableArray<RuleFile> ReadRuleFiles(ImmutableArray<AdditionalText> files, CancellationToken cancellationToken) =>
        ReadRuleFiles(files, options: null, cancellationToken);

    /// <summary>
    /// The rule files among a project's AdditionalFiles, in order. A file with <c>SagaroLayer</c> metadata (the package
    /// and install-local add it; see <see cref="SagaroFileMetadata"/>) is a rule file at that layer wherever it is;
    /// any other <c>.sagaro/rules/*.yaml</c> gets its layer from its path.
    /// </summary>
    public static ImmutableArray<RuleFile> ReadRuleFiles(ImmutableArray<AdditionalText> files, AnalyzerConfigOptionsProvider? options, CancellationToken cancellationToken)
    {
        ImmutableArray<RuleFile>.Builder ruleFiles = ImmutableArray.CreateBuilder<RuleFile>();
        foreach (AdditionalText file in files)
        {
            SagaroFileMetadata metadata = SagaroFileMetadata.Of(file, options);
            if (metadata.Kind != SagaroFileKind.Rule && !(metadata.Kind is null && IsRuleFile(file.Path)))
            {
                continue;
            }

            string? text = file.GetText(cancellationToken)?.ToString();
            if (text is not null)
            {
                ruleFiles.Add(new RuleFile(file.Path, text, metadata.Layer, metadata.BaseDirectory));
            }
        }

        return ruleFiles.ToImmutable();
    }

    /// <summary>Loads rules from a project's AdditionalFiles; anything that isn't a rule file is skipped.</summary>
    public static RuleLoadResult Load(ImmutableArray<AdditionalText> files, CancellationToken cancellationToken) =>
        Load(ReadRuleFiles(files, cancellationToken));

    /// <summary>Loads rules from a project's AdditionalFiles with their metadata; anything that isn't a rule file is skipped.</summary>
    public static RuleLoadResult Load(ImmutableArray<AdditionalText> files, AnalyzerConfigOptionsProvider? options, CancellationToken cancellationToken) =>
        Load(ReadRuleFiles(files, options, cancellationToken));

    /// <summary>Loads rules from rule files; a file without a layer that isn't under <c>.sagaro/rules/</c> is skipped.</summary>
    public static RuleLoadResult Load(IEnumerable<RuleFile> files)
    {
        List<RuleFile> ruleFiles = [.. files.Where(f => f.Layer is not null || IsRuleFile(f.Path))];
        Dictionary<RuleFile, RuleLayer> layers = AssignLayers(ruleFiles);

        List<Rule> all = [];
        HashSet<Rule> broken = [];
        ImmutableArray<RuleLoadError>.Builder errors = ImmutableArray.CreateBuilder<RuleLoadError>();
        foreach (RuleFile file in ruleFiles)
        {
            RuleParseResult parsed = RuleParser.Parse(file.Path, file.Text);
            errors.AddRange(parsed.Errors);
            if (parsed.Rule is not { } rule)
            {
                continue;
            }

            rule.Id = RuleIds.Normalize(rule.Id);
            rule.Layer = layers[file];
            rule.BaseDirectoryOverride = file.BaseDirectory;
            all.Add(rule);
            if (parsed.HasFatalErrors)
            {
                broken.Add(rule);
            }
        }

        HashSet<string> usedIds = new(all.Select(r => r.Id), StringComparer.OrdinalIgnoreCase);
        foreach (Rule rule in all.Where(r => !RuleIds.IsInPool(r.Id)))
        {
            errors.Add(Error(rule, "id",
                $"Id '{rule.Id}' can't be used: rule ids must be {RuleIds.PoolFirstId}-{RuleIds.PoolLastId} ({RuleIds.SuggestionId} and {RuleIds.InvalidRuleId} are reserved for Sagaro Rules itself). "
                + $"Change it to an unused id in that range, e.g. {NextFree(usedIds, rule.IsFromStore)}."));
            broken.Add(rule);
        }

        foreach (Rule rule in all.Where(r => r.IsFromStore && RuleIds.IsInPool(r.Id) && !RuleIds.IsInStorePool(r.Id)))
        {
            Rule.KeyLocation location = rule.LocationOf("id");
            errors.Add(new RuleLoadError(rule.Path,
                $"{rule.Id} is a store rule with an id from the repo range. Store rules use {RuleIds.StorePoolFirstId}-{RuleIds.PoolLastId} so they never collide with the repo's own rules; "
                + "give it an unused id from that range (sagaro-rules list shows the ids in use).",
                location.Span, location.LineSpan, isWarning: true));
        }

        foreach (IGrouping<(string Id, int Rank), Rule> sameLayer in all.Where(r => RuleIds.IsInPool(r.Id)).GroupBy(r => (r.Id, Rank(r))))
        {
            List<Rule> claimants = [.. sameLayer.OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase)];
            if (claimants.Count < 2)
            {
                continue;
            }

            bool sameNames = claimants.Select(r => r.FileName).Distinct(StringComparer.OrdinalIgnoreCase).Count() < claimants.Count;
            string names = JoinAnd(claimants.Select(r => sameNames ? r.Path : r.FileName));
            foreach (Rule rule in claimants)
            {
                errors.Add(Error(rule, "id",
                    $"{rule.Id} is claimed by {claimants.Count} rule files at the same level ({names}), so none of them runs. "
                    + $"Give all but one of them another id; {NextFree(usedIds, rule.IsFromStore)} is free."));
                broken.Add(rule);
            }
        }

        ImmutableArray<RuleShadowing>.Builder shadowed = ImmutableArray.CreateBuilder<RuleShadowing>();
        List<Rule> winners = [];
        foreach (IGrouping<string, Rule> byId in all.Where(r => RuleIds.IsInPool(r.Id)).GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase))
        {
            int top = byId.Max(Rank);
            List<Rule> atTop = [.. byId.Where(r => Rank(r) == top)];
            if (!RuleLayers.IsStore(atTop[0].Layer))
            {
                foreach (Rule hidden in byId.Where(r => r.IsFromStore))
                {
                    shadowed.Add(new RuleShadowing(hidden, atTop[0], RuleShadowKind.SameId));
                }
            }

            if (atTop.Count == 1 && !broken.Contains(atTop[0]) && atTop[0].Enabled)
            {
                winners.Add(atTop[0]);
            }
        }

        // A store rule that is the same rule as one in the repo (promoted with --pr, or adopted from here) would report twice.
        Dictionary<string, Rule> inRepo = [];
        foreach (Rule rule in winners.Where(r => !r.IsFromStore))
        {
            string key = DefinitionKey(rule);
            if (!inRepo.ContainsKey(key))
            {
                inRepo[key] = rule;
            }
        }

        ImmutableArray<Rule>.Builder rules = ImmutableArray.CreateBuilder<Rule>();
        foreach (Rule rule in winners)
        {
            if (rule.IsFromStore && inRepo.TryGetValue(DefinitionKey(rule), out Rule? same))
            {
                shadowed.Add(new RuleShadowing(rule, same, RuleShadowKind.Duplicate));
                continue;
            }

            rules.Add(rule);
        }

        return new RuleLoadResult(rules.ToImmutable(), errors.ToImmutable(), shadowed.ToImmutable(), all.ToImmutableArray());
    }

    /// <summary>What makes two rules the same rule: kind, patterns (whitespace ignored), replacement, require/forbid, scope.</summary>
    public static string DefinitionKey(Rule rule)
    {
        static string Squash(string? s) => new string((s ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
        static string List(IEnumerable<string> items) => string.Join(",", items.Select(Squash).OrderBy(x => x, StringComparer.Ordinal));
        string definition = rule.Kind switch
        {
            RuleKind.Require => $"require|{Squash(rule.Require!.On)}|{Squash(rule.Require.DerivesFrom)}|{Squash(rule.Require.WithAttribute)}|{List(rule.Require.AnyAttribute)}",
            RuleKind.Forbid => $"forbid|{List(rule.Forbid!.Namespaces)}",
            _ => $"match|{List(rule.Matches)}|{Squash(rule.Replace)}",
        };
        string scope = rule.Scope is { IsEmpty: false } s ? $"|{List(s.Include)}|{List(s.Exclude)}|{List(s.Projects)}" : "";
        return definition + scope;
    }

    /// <summary>
    /// The layer of each file: its own, or (for in-repo files without one) repo for the shallowest <c>.sagaro</c> folder
    /// and project for deeper ones, which is how layering worked before the user store.
    /// </summary>
    private static Dictionary<RuleFile, RuleLayer> AssignLayers(List<RuleFile> files)
    {
        Dictionary<RuleFile, RuleLayer> layers = [];
        List<RuleFile> unknown = [.. files.Where(f => f.Layer is null)];
        int shallowest = unknown.Count == 0 ? 0 : unknown.Min(f => DepthOf(f.Path));
        foreach (RuleFile file in files)
        {
            layers[file] = file.Layer ?? (DepthOf(file.Path) == shallowest ? RuleLayer.Repo : RuleLayer.Project);
        }

        return layers;
    }

    /// <summary>
    /// Precedence for the same id: the store's layers by layer, then every in-repo file above them by how deep its
    /// <c>.sagaro</c> folder is, so the deepest folder wins whether a file is labelled repo or project (root,
    /// <c>src</c> and <c>src/App</c> rank in that order, as they always have). Two in-repo files at one depth clash.
    /// </summary>
    private static int Rank(Rule rule) =>
        rule.IsFromStore ? RuleLayers.Precedence(rule.Layer) : InRepoRankBase + DepthOf(rule.Path);

    private static int DepthOf(string path) => RulePaths.BaseDirectoryOf(path).Count(c => c == '/');

    private static RuleLoadError Error(Rule rule, string key, string message)
    {
        Rule.KeyLocation location = rule.LocationOf(key);
        return new RuleLoadError(rule.Path, message, location.Span, location.LineSpan, isWarning: false);
    }

    private static string NextFree(HashSet<string> used, bool store)
    {
        (int first, int last) = RuleIds.RangeFor(store);
        for (int i = first; i <= last; i++)
        {
            string id = RuleIds.Format(i);
            if (!used.Contains(id))
            {
                return id;
            }
        }

        return RuleIds.Format(last);
    }

    private static string JoinAnd(IEnumerable<string> items)
    {
        List<string> list = [.. items];
        return list.Count <= 2 ? string.Join(" and ", list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[list.Count - 1];
    }
}
