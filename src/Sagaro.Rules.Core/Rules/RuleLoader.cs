using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Finds rule files and resolves layering: when two layers define the same id, the most specific
/// (deepest) file wins, so a project's <c>.sagaro/rules/</c> overrides the repo root's <c>.sagaro/rules/</c>.
/// </summary>
public static class RuleLoader
{
    public static bool IsRuleFile(string path)
    {
        string p = path.Replace('\\', '/');
        return p.IndexOf("/.sagaro/rules/", StringComparison.OrdinalIgnoreCase) >= 0
            && (p.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".yml", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Loads rules from a project's AdditionalFiles; anything that isn't a rule file is skipped.</summary>
    public static RuleLoadResult Load(ImmutableArray<AdditionalText> files, CancellationToken cancellationToken)
    {
        List<RuleFile> ruleFiles = [];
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

        return Load(ruleFiles);
    }

    /// <summary>Loads rules from (path, text) pairs; anything that isn't a rule file is skipped.</summary>
    public static RuleLoadResult Load(IEnumerable<RuleFile> files)
    {
        List<Rule> all = [];
        ImmutableArray<RuleLoadError>.Builder errors = ImmutableArray.CreateBuilder<RuleLoadError>();
        foreach (RuleFile file in files)
        {
            if (!IsRuleFile(file.Path))
            {
                continue;
            }

            RuleParseResult parsed = RuleParser.Parse(file.Path, file.Text);
            foreach (string error in parsed.Errors)
            {
                errors.Add(new RuleLoadError(file.Path, error));
            }

            if (parsed.Rule is not { } rule)
            {
                continue;
            }

            if (!RuleIds.IsInPool(rule.Id))
            {
                errors.Add(new RuleLoadError(file.Path, $"id '{rule.Id}' must be in the range {RuleIds.PoolFirstId}-{RuleIds.PoolLastId}"));
                continue;
            }

            rule.Depth = Path.GetDirectoryName(file.Path)?.Replace('\\', '/').Count(c => c == '/') ?? 0;
            all.Add(rule);
        }

        ImmutableArray<Rule> rules = all
            .GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(r => r.Depth).First())
            .Where(r => r.Enabled)
            .ToImmutableArray();
        return new RuleLoadResult(rules, errors.ToImmutable());
    }
}
