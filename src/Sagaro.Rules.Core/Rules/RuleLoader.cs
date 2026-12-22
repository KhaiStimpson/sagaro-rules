using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Text;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Finds rule files and resolves layering. Every file has a layer (<see cref="RuleLayer"/>, docs/store.md): global,
/// user repo and user project in the user store, then rule packs (docs/packs.md), then repo and project in the repo. When
/// two layers define the same id, the higher layer wins, so the repo overrides its packs and the store; among in-repo files the deepest <c>.sagaro</c> folder
/// wins (a project's <c>.sagaro/rules/</c> overrides <c>src</c>'s, which overrides the root's). A file loaded without
/// a layer gets one from its path: a <c>.sagaro/rules/</c> folder at the shallowest depth
/// is the repo layer, deeper ones are project layers. A winning file that is broken (or claims an id another file at
/// its layer also claims) switches the id off. A file with only <c>id</c> and <c>enabled: true</c> switches on the rule the next layer down
/// defines. A store rule that is the same rule as an in-repo (or pack) rule is skipped.
/// </summary>
public static class RuleLoader
{
    /// <summary>Above the store's and the packs' precedence: in-repo files rank from here by folder depth.</summary>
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

    /// <summary>
    /// The rule files among a project's AdditionalFiles, in order. A file with <c>SagaroLayer</c> metadata (the package
    /// and install-local add it; see <see cref="SagaroFileMetadata"/>) is a rule file at that layer wherever it is;
    /// any other <c>.sagaro/rules/*.yaml</c> gets its layer from its path.
    /// </summary>
    public static ImmutableArray<RuleFile> ReadRuleFiles(ImmutableArray<AdditionalText> files, AnalyzerConfigOptionsProvider? options, CancellationToken cancellationToken) =>
        SagaroFileMetadata.ReadFiles(files, options, SagaroFileKind.Rule, IsRuleFile, cancellationToken)
            .Select(f => new RuleFile(f.Path, f.Text, f.Metadata.Layer, f.Metadata.BaseDirectory, f.Metadata.Pack))
            .ToImmutableArray();

    /// <summary>Loads rules from a project's AdditionalFiles with their metadata; anything that isn't a rule file is skipped.</summary>
    public static RuleLoadResult Load(ImmutableArray<AdditionalText> files, AnalyzerConfigOptionsProvider? options, CancellationToken cancellationToken) =>
        Load(ReadRuleFiles(files, options, cancellationToken));

    /// <summary>Loads rules from rule files; a file without a layer that isn't under <c>.sagaro/rules/</c> is skipped.</summary>
    public static RuleLoadResult Load(IEnumerable<RuleFile> files)
    {
        Loading loading = new();
        loading.Parse([.. files.Where(f => f.Layer is not null || IsRuleFile(f.Path))]);
        loading.RejectIdsOutsideThePool();
        loading.WarnAboutRepoIdsInTheStore();
        loading.WarnAboutPackIdsWithoutAPack();
        loading.RejectIdsClaimedTwice();
        return loading.Resolve();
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
    /// Precedence for the same id: the store's layers and packs by layer, then every in-repo file above them by how deep its
    /// <c>.sagaro</c> folder is, so the deepest folder wins whether a file is labelled repo or project (root,
    /// <c>src</c> and <c>src/App</c> rank in that order, as they always have). Two in-repo files at one depth clash.
    /// </summary>
    private static int Rank(Rule rule) =>
        IsInRepo(rule) ? InRepoRankBase + DepthOf(rule.Path) : RuleLayers.Precedence(rule.Layer);

    private static bool IsInRepo(Rule rule) => rule.Layer is RuleLayer.Repo or RuleLayer.Project;

    /// <summary>
    /// Packs have their own range, so a pack never takes an id a repo might use. In-repo files can use a pack's ids, to
    /// override its rules or switch them on or off; the store ranks below packs, so there it would only be a mistake.
    /// </summary>
    private static bool HasAllowedId(Rule rule) => rule.Layer switch
    {
        RuleLayer.Pack => RuleIds.IsInPackPool(rule.Id),
        RuleLayer.Repo or RuleLayer.Project => RuleIds.IsRuleId(rule.Id),
        _ => RuleIds.IsInPool(rule.Id),
    };

    private static int DepthOf(string path) => RulePaths.BaseDirectoryOf(path).Count(c => c == '/');

    /// <summary>One <see cref="Load(IEnumerable{RuleFile})"/>: the rules read so far, which of them can't run, and what to report.</summary>
    private sealed class Loading
    {
        private readonly List<Rule> _all = [];
        private readonly HashSet<Rule> _broken = [];
        private readonly HashSet<int> _usedIds = [];
        private readonly ImmutableArray<RuleLoadError>.Builder _errors = ImmutableArray.CreateBuilder<RuleLoadError>();
        private readonly ImmutableArray<RuleShadowing>.Builder _shadowed = ImmutableArray.CreateBuilder<RuleShadowing>();

        private IEnumerable<Rule> InPool => _all.Where(HasAllowedId);

        public void Parse(List<RuleFile> files)
        {
            Dictionary<RuleFile, RuleLayer> layers = AssignLayers(files);
            foreach (RuleFile file in files)
            {
                RuleParseResult parsed = RuleParser.Parse(file.Path, file.Text);
                string? pack = layers[file] == RuleLayer.Pack ? file.Pack ?? "(unnamed)" : null;
                _errors.AddRange(pack is null ? parsed.Errors : parsed.Errors.Select(e => e.FromPack(pack)));
                if (parsed.Rule is not { } rule)
                {
                    continue;
                }

                rule.Id = RuleIds.Normalize(rule.Id);
                rule.Layer = layers[file];
                rule.BaseDirectoryOverride = file.BaseDirectory;
                rule.Pack = pack;
                _all.Add(rule);
                if (RuleIds.TryParse(rule.Id, out int number))
                {
                    _usedIds.Add(number);
                }

                if (parsed.HasFatalErrors)
                {
                    _broken.Add(rule);
                }
            }
        }

        public void RejectIdsOutsideThePool()
        {
            foreach (Rule rule in _all.Where(r => !HasAllowedId(r)))
            {
                _errors.Add(rule.Pack is not null ? rule.ErrorAt("id",
                    $"Id '{rule.Id}' can't be used in a rule pack: pack rules must be {RuleIds.PackPoolFirstId}-{RuleIds.PackPoolLastId}, inside the block of {RuleIds.PackBlockSize} reserved for the pack.") : rule.ErrorAt("id",
                    $"Id '{rule.Id}' can't be used: rule ids must be {RuleIds.PoolFirstId}-{RuleIds.PoolLastId} ({RuleIds.SuggestionId} and {RuleIds.InvalidRuleId} are reserved for Sagaro Rules itself). "
                    + $"Change it to an unused id in that range, e.g. {RuleIds.NextFree(_usedIds, rule.IsFromStore)}."));
                _broken.Add(rule);
            }
        }

        public void WarnAboutRepoIdsInTheStore()
        {
            foreach (Rule rule in InPool.Where(r => r.IsFromStore && !RuleIds.IsInStorePool(r.Id)))
            {
                _errors.Add(rule.ErrorAt("id",
                    $"{rule.Id} is a store rule with an id from the repo range. Store rules use {RuleIds.StorePoolFirstId}-{RuleIds.PoolLastId} so they never collide with the repo's own rules; "
                    + "give it an unused id from that range (sagaro-rules list shows the ids in use).",
                    isWarning: true));
            }
        }

        /// <summary>
        /// An in-repo rule with a pack id that no pack here has: a new rule that took a pack's id, or an override the pack
        /// has since dropped. A file that only switches a rule on or off does nothing in a project without the pack, so it is
        /// only reported where the pack (its id block) is referenced: one repo-wide file must be fine in every project.
        /// </summary>
        public void WarnAboutPackIdsWithoutAPack()
        {
            HashSet<string> packIds = new(_all.Where(r => r.Pack is not null).Select(r => r.Id), StringComparer.Ordinal);
            HashSet<int> packBlocks = [.. packIds.Select(RuleIds.PackBlockOf)];
            foreach (Rule rule in _all.Where(r => IsInRepo(r) && RuleIds.IsInPackPool(r.Id) && !packIds.Contains(r.Id)))
            {
                if (rule.HasCheck)
                {
                    _errors.Add(rule.ErrorAt("id",
                        $"{rule.Id} is an id for rule packs ({RuleIds.PackPoolFirstId}-{RuleIds.PackPoolLastId}), and no pack this project references has it, so this rule overrides nothing. "
                        + $"Reference the pack, or give the rule an id of your own, e.g. {RuleIds.NextFree(_usedIds, store: false)}.",
                        isWarning: true));
                }
                else if (packBlocks.Contains(RuleIds.PackBlockOf(rule.Id)))
                {
                    _errors.Add(rule.ErrorAt("id", $"No rule pack this project references has a rule {rule.Id}, so there is nothing to switch {(rule.Enabled ? "on" : "off")}. Check the id, or delete this file.", isWarning: true));
                }
            }
        }

        public void RejectIdsClaimedTwice()
        {
            foreach (IGrouping<(string Id, int Rank), Rule> sameLayer in InPool.GroupBy(r => (r.Id, Rank(r))))
            {
                List<Rule> claimants = [.. sameLayer.OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase)];
                if (claimants.Count < 2)
                {
                    continue;
                }

                bool sameNames = claimants.Select(r => r.FileName).Distinct(StringComparer.OrdinalIgnoreCase).Count() < claimants.Count;
                string names = WordList.And([.. claimants.Select(r => r.Pack is { } pack ? $"{r.FileName} in pack {pack}" : sameNames ? r.Path : r.FileName)]);
                foreach (Rule rule in claimants)
                {
                    string advice = rule.Pack is not null ? "Each pack must keep to its own block of ids: tell the packs' authors, or add a rule with this id to the repo to decide what it does."
                        : RuleIds.IsInPackPool(rule.Id) ? "Keep one of them."
                        : $"Give all but one of them another id; {RuleIds.NextFree(_usedIds, rule.IsFromStore)} is free.";
                    _errors.Add(rule.ErrorAt("id", $"{rule.Id} is claimed by {claimants.Count} rule files at the same level ({names}), so none of them runs. {advice}"));
                    _broken.Add(rule);
                }
            }
        }

        public RuleLoadResult Resolve()
        {
            ImmutableArray<Rule> rules = WithoutDuplicatesOfRepoRules(PickWinners());
            return new RuleLoadResult(rules, _errors.ToImmutable(), _shadowed.ToImmutable(), _all.ToImmutableArray());
        }

        /// <summary>For each id, the rule of the highest layer, unless that one is broken or disabled.</summary>
        private List<Rule> PickWinners()
        {
            List<Rule> winners = [];
            foreach (IGrouping<string, Rule> byId in InPool.GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase))
            {
                int top = byId.Max(Rank);
                List<Rule> atTop = [.. byId.Where(r => Rank(r) == top)];
                if (!atTop[0].IsFromStore)
                {
                    foreach (Rule hidden in byId.Where(r => r.IsFromStore))
                    {
                        _shadowed.Add(new RuleShadowing(hidden, atTop[0], RuleShadowKind.SameId));
                    }
                }

                if (atTop.Count == 1 && !_broken.Contains(atTop[0]) && atTop[0].Enabled && (atTop[0].IsSwitchOn ? SwitchedOnBy(atTop[0], byId) : atTop[0]) is { } winner)
                {
                    winners.Add(winner);
                }
            }

            return winners;
        }

        /// <summary>
        /// The rule <paramref name="file"/> (only <c>id</c> and <c>enabled: true</c>) switches on: the next one down that says
        /// what to check, unless that one is broken. An in-repo file never switches on a store rule: CI doesn't have it.
        /// </summary>
        private Rule? SwitchedOnBy(Rule file, IEnumerable<Rule> sameId)
        {
            foreach (IGrouping<int, Rule> level in sameId
                .Where(r => Rank(r) < Rank(file) && (file.IsFromStore || !r.IsFromStore))
                .GroupBy(Rank)
                .OrderByDescending(g => g.Key))
            {
                if (level.Any(_broken.Contains))
                {
                    return null;
                }

                if (level.FirstOrDefault(r => r.HasCheck) is { } rule)
                {
                    rule.Enabled = true;
                    file.TurnsOn = rule;
                    return rule;
                }
            }

            // Pack ids: WarnAboutPackIdsWithoutAPack has decided whether that matters in this project.
            if (file.Pack is not null || !RuleIds.IsInPackPool(file.Id))
            {
                _errors.Add(file.ErrorAt("id", $"This file only switches {file.Id} on, but no layer below it has a rule {file.Id}. Add one of 'match' (a C# pattern), 'require' or 'forbid' to make it a rule, or delete it."));
            }

            return null;
        }

        /// <summary>A store rule that is the same rule as one in the repo or its packs (promoted with --pr, adopted from here, or since published in a pack) would report twice.</summary>
        private ImmutableArray<Rule> WithoutDuplicatesOfRepoRules(List<Rule> winners)
        {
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
                    _shadowed.Add(new RuleShadowing(rule, same, RuleShadowKind.Duplicate));
                    continue;
                }

                rules.Add(rule);
            }

            return rules.ToImmutable();
        }
    }
}
