using System.Globalization;

namespace Sagaro.Rules.Core.Baselines;

/// <summary>
/// The burn-down of one baseline against the violations there are now. A baseline only shrinks: <see cref="Shrunk"/>
/// keeps the entries that still occur and never adds the new ones.
/// </summary>
public sealed class BaselineUpdate
{
    private BaselineUpdate(Baseline previous, Baseline shrunk, IReadOnlyList<BaselineEntry> fixedEntries, IReadOnlyList<BaselineEntry> suppressed, IReadOnlyList<BaselineEntry> newEntries)
    {
        Previous = previous;
        Shrunk = shrunk;
        Fixed = fixedEntries;
        Suppressed = suppressed;
        New = newEntries;
    }

    public Baseline Previous { get; }

    /// <summary>The previous entries that still occur.</summary>
    public Baseline Shrunk { get; }

    /// <summary>Baselined violations that are gone.</summary>
    public IReadOnlyList<BaselineEntry> Fixed { get; }

    /// <summary>Baselined violations that the code now suppresses (e.g. with <c>#pragma warning disable</c>): they no longer need an entry.</summary>
    public IReadOnlyList<BaselineEntry> Suppressed { get; }

    /// <summary>Violations that are not baselined (they are reported at full severity).</summary>
    public IReadOnlyList<BaselineEntry> New { get; }

    /// <summary>E.g. <c>SR0001: 42 baselined → 37 (5 fixed). 3 new violations are NOT baselined.</c></summary>
    public string Summary
    {
        get
        {
            string text = string.Format(CultureInfo.InvariantCulture, "{0}: {1} baselined → {2} ({3}).", Previous.RuleId, Previous.Entries.Count, Shrunk.Entries.Count, Gone(Fixed.Count, Suppressed.Count));
            return New.Count switch
            {
                0 => text,
                1 => text + " 1 new violation is NOT baselined.",
                _ => text + string.Format(CultureInfo.InvariantCulture, " {0} new violations are NOT baselined.", New.Count),
            };
        }
    }

    /// <summary><c>5 fixed</c>, or <c>5 fixed, 2 suppressed</c>.</summary>
    public static string Gone(int fixedCount, int suppressedCount) =>
        string.Format(CultureInfo.InvariantCulture, suppressedCount == 0 ? "{0} fixed" : "{0} fixed, {1} suppressed", fixedCount, suppressedCount);

    /// <summary>Compares with the violations that are reported now (<paramref name="current"/>) and the ones the code suppresses.</summary>
    public static BaselineUpdate Compare(Baseline previous, IEnumerable<BaselineEntry> current, IEnumerable<BaselineEntry> suppressed)
    {
        List<BaselineEntry> now = [.. current];
        HashSet<string> nowFingerprints = new(now.Select(e => e.Fingerprint), StringComparer.Ordinal);
        HashSet<string> previousFingerprints = new(previous.Entries.Select(e => e.Fingerprint), StringComparer.Ordinal);
        List<BaselineEntry> kept = [.. previous.Entries.Where(e => nowFingerprints.Contains(e.Fingerprint))];
        HashSet<string> suppressedFingerprints = new(suppressed.Select(e => e.Fingerprint), StringComparer.Ordinal);
        ILookup<bool, BaselineEntry> gone = previous.Entries.Where(e => !nowFingerprints.Contains(e.Fingerprint)).ToLookup(e => suppressedFingerprints.Contains(e.Fingerprint));
        List<BaselineEntry> newEntries = [.. now.Where(e => !previousFingerprints.Contains(e.Fingerprint))];
        return new BaselineUpdate(previous, new Baseline(previous.RuleId, kept), [.. gone[false]], [.. gone[true]], newEntries);
    }
}
