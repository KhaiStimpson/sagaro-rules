namespace Sagaro.Rules.Core.Baselines;

/// <summary>The recorded violations of one rule (<c>.sagaro/baseline/&lt;id&gt;.json</c>): reported as hidden, never at full severity.</summary>
public sealed class Baseline
{
    public Baseline(string ruleId, IEnumerable<BaselineEntry> entries)
    {
        RuleId = ruleId;
        Entries = entries
            .OrderBy(e => e.File, StringComparer.Ordinal)
            .ThenBy(e => e.Snippet, StringComparer.Ordinal)
            .ThenBy(e => e.Fingerprint, StringComparer.Ordinal)
            .ToList();
    }

    public string RuleId { get; }

    /// <summary>Sorted by file, snippet and fingerprint, so the file diffs cleanly.</summary>
    public IReadOnlyList<BaselineEntry> Entries { get; }

    public bool Contains(string fingerprint) => Entries.Any(e => e.Fingerprint == fingerprint);
}
