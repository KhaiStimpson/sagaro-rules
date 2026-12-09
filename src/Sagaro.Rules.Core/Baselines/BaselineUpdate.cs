using System.Globalization;

namespace Sagaro.Rules.Core.Baselines;

/// <summary>
/// The burn-down of one baseline against the violations there are now. A baseline only shrinks: <see cref="Shrunk"/>
/// keeps the entries that still occur and never adds the new ones.
/// </summary>
public sealed class BaselineUpdate
{
    private BaselineUpdate(Baseline previous, Baseline shrunk, IReadOnlyList<BaselineEntry> fixedEntries, IReadOnlyList<BaselineEntry> newEntries)
    {
        Previous = previous;
        Shrunk = shrunk;
        Fixed = fixedEntries;
        New = newEntries;
    }

    public Baseline Previous { get; }

    /// <summary>The previous entries that still occur.</summary>
    public Baseline Shrunk { get; }

    /// <summary>Baselined violations that are gone.</summary>
    public IReadOnlyList<BaselineEntry> Fixed { get; }

    /// <summary>Violations that are not baselined (they are reported at full severity).</summary>
    public IReadOnlyList<BaselineEntry> New { get; }

    /// <summary>E.g. <c>SR0001: 42 baselined → 37 (5 fixed). 3 new violations are NOT baselined.</c></summary>
    public string Summary
    {
        get
        {
            string text = string.Format(CultureInfo.InvariantCulture, "{0}: {1} baselined → {2} ({3} fixed).", Previous.RuleId, Previous.Entries.Count, Shrunk.Entries.Count, Fixed.Count);
            return New.Count switch
            {
                0 => text,
                1 => text + " 1 new violation is NOT baselined.",
                _ => text + string.Format(CultureInfo.InvariantCulture, " {0} new violations are NOT baselined.", New.Count),
            };
        }
    }

    public static BaselineUpdate Compare(Baseline previous, IEnumerable<BaselineEntry> current)
    {
        List<BaselineEntry> now = [.. current];
        HashSet<string> nowFingerprints = new(now.Select(e => e.Fingerprint), StringComparer.Ordinal);
        HashSet<string> previousFingerprints = new(previous.Entries.Select(e => e.Fingerprint), StringComparer.Ordinal);
        List<BaselineEntry> kept = [.. previous.Entries.Where(e => nowFingerprints.Contains(e.Fingerprint))];
        List<BaselineEntry> fixedEntries = [.. previous.Entries.Where(e => !nowFingerprints.Contains(e.Fingerprint))];
        List<BaselineEntry> newEntries = [.. now.Where(e => !previousFingerprints.Contains(e.Fingerprint))];
        return new BaselineUpdate(previous, new Baseline(previous.RuleId, kept), fixedEntries, newEntries);
    }
}
