using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Finds rule files and resolves layering: when two layers define the same id, the most specific
/// (deepest) file wins, so a project's <c>.sagaro/rules/</c> overrides the repo root's <c>.sagaro/rules/</c>.
/// A winning file that is broken (or claims an id another file at its layer also claims) switches the id off.
/// </summary>
public static class RuleLoader
{
    public static bool IsRuleFile(string path)
    {
        string p = path.Replace('\\', '/');
        return (p.IndexOf("/.sagaro/rules/", StringComparison.OrdinalIgnoreCase) >= 0 || p.StartsWith(".sagaro/rules/", StringComparison.OrdinalIgnoreCase))
            && (p.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".yml", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The rule files among a project's AdditionalFiles, in order.</summary>
    public static ImmutableArray<RuleFile> ReadRuleFiles(ImmutableArray<AdditionalText> files, CancellationToken cancellationToken)
    {
        ImmutableArray<RuleFile>.Builder ruleFiles = ImmutableArray.CreateBuilder<RuleFile>();
        foreach (AdditionalText file in files)
        {
            if (!IsRuleFile(file.Path))
            {
                continue;
            }

            string? text = file.GetText(cancellationToken)?.ToString();
            if (text is not null)
            {
                ruleFiles.Add(new RuleFile(file.Path, text));
            }
        }

        return ruleFiles.ToImmutable();
    }

    /// <summary>Loads rules from a project's AdditionalFiles; anything that isn't a rule file is skipped.</summary>
    public static RuleLoadResult Load(ImmutableArray<AdditionalText> files, CancellationToken cancellationToken) =>
        Load(ReadRuleFiles(files, cancellationToken));

    /// <summary>Loads rules from (path, text) pairs; anything that isn't a rule file is skipped.</summary>
    public static RuleLoadResult Load(IEnumerable<RuleFile> files)
    {
        List<Rule> all = [];
        HashSet<Rule> broken = [];
        ImmutableArray<RuleLoadError>.Builder errors = ImmutableArray.CreateBuilder<RuleLoadError>();
        foreach (RuleFile file in files)
        {
            if (!IsRuleFile(file.Path))
            {
                continue;
            }

            RuleParseResult parsed = RuleParser.Parse(file.Path, file.Text);
            errors.AddRange(parsed.Errors);
            if (parsed.Rule is not { } rule)
            {
                continue;
            }

            rule.Id = RuleIds.Normalize(rule.Id);
            rule.Depth = rule.BaseDirectory.Count(c => c == '/');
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
                + $"Change it to an unused id in that range, e.g. {NextFree(usedIds)}."));
            broken.Add(rule);
        }

        foreach (IGrouping<(string Id, int Depth), Rule> sameLayer in all.Where(r => RuleIds.IsInPool(r.Id)).GroupBy(r => (r.Id, r.Depth)))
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
                    + $"Give all but one of them another id; {NextFree(usedIds)} is free."));
                broken.Add(rule);
            }
        }

        ImmutableArray<Rule> rules = all
            .Where(r => RuleIds.IsInPool(r.Id))
            .GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Where(r => r.Depth == g.Max(x => x.Depth)).ToList())
            .Where(winners => winners.Count == 1 && !broken.Contains(winners[0]) && winners[0].Enabled)
            .Select(winners => winners[0])
            .ToImmutableArray();
        return new RuleLoadResult(rules, errors.ToImmutable());
    }

    private static RuleLoadError Error(Rule rule, string key, string message)
    {
        Rule.KeyLocation location = rule.LocationOf(key);
        return new RuleLoadError(rule.Path, message, location.Span, location.LineSpan, isWarning: false);
    }

    private static string NextFree(HashSet<string> used)
    {
        for (int i = RuleIds.PoolFirst; i <= RuleIds.PoolLast; i++)
        {
            string id = RuleIds.Format(i);
            if (!used.Contains(id))
            {
                return id;
            }
        }

        return RuleIds.PoolLastId;
    }

    private static string JoinAnd(IEnumerable<string> items)
    {
        List<string> list = [.. items];
        return list.Count <= 2 ? string.Join(" and ", list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[list.Count - 1];
    }
}
