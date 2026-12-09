using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Rules;

internal sealed class RuleLoadError
{
    public RuleLoadError(string path, string message) { Path = path; Message = message; }
    public string Path { get; }
    public string Message { get; }
}

/// <summary>
/// Finds rule files among the project's AdditionalFiles and resolves layering:
/// when two layers define the same id, the most specific (deepest) file wins,
/// so a project's <c>.sagaro/rules/</c> overrides the repo root's <c>.sagaro/rules/</c>.
/// </summary>
internal static class RuleLoader
{
    public static bool IsRuleFile(string path)
    {
        var p = path.Replace('\\', '/');
        return p.IndexOf("/.sagaro/rules/", StringComparison.OrdinalIgnoreCase) >= 0
            && (p.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".yml", StringComparison.OrdinalIgnoreCase));
    }

    public static ImmutableArray<Rule> Load(ImmutableArray<AdditionalText> files, CancellationToken ct, List<RuleLoadError> errors)
    {
        var all = new List<Rule>();
        foreach (var file in files)
        {
            if (!IsRuleFile(file.Path)) continue;
            var text = file.GetText(ct)?.ToString();
            if (text is null) continue;

            var fileErrors = new List<string>();
            var rule = RuleParser.Parse(file.Path, text, fileErrors);
            foreach (var e in fileErrors) errors.Add(new RuleLoadError(file.Path, e));
            if (rule is null) continue;

            if (!Descriptors.TryGetPoolDescriptor(rule.Id, out _))
            {
                errors.Add(new RuleLoadError(file.Path, $"id '{rule.Id}' must be in the range {Descriptors.PoolFirstId}-{Descriptors.PoolLastId}"));
                continue;
            }

            rule.Depth = Path.GetDirectoryName(file.Path)?.Replace('\\', '/').Count(c => c == '/') ?? 0;
            all.Add(rule);
        }

        return all
            .GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(r => r.Depth).First())
            .Where(r => r.Enabled)
            .ToImmutableArray();
    }
}
