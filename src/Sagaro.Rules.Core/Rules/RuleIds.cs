using System.Globalization;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Roslyn needs every diagnostic id declared before rule files are read, so the engine declares a
/// fixed pool that rules claim ids from: SR0001..SR4999 for repo, project and store rules, SR5000..SR8999 for rule
/// packs. Per-rule ids keep .editorconfig overrides, #pragma and NoWarn working as developers expect.
/// </summary>
public static class RuleIds
{
    public const string Prefix = "SR";
    public const int PoolFirst = 1;
    public const int PoolLast = 4999;
    public const string PoolFirstId = "SR0001";
    public const string PoolLastId = "SR4999";

    /// <summary>New repo and project rules take ids from <c>SR0001</c>-<c>SR3999</c>.</summary>
    public const int RepoPoolLast = 3999;

    /// <summary>New store rules (<c>~/.sagaro</c>) take ids from <c>SR4000</c>-<c>SR4999</c>, so they never collide with new repo rules.</summary>
    public const int StorePoolFirst = 4000;
    public const string StorePoolFirstId = "SR4000";

    /// <summary>
    /// Rule packs (NuGet packages of rule files) take ids from <c>SR5000</c>-<c>SR8999</c>, in blocks of
    /// <see cref="PackBlockSize"/> that <c>packs/registry.yaml</c> hands out, so two packs never collide.
    /// </summary>
    public const int PackPoolFirst = 5000;
    public const int PackPoolLast = 8999;
    public const string PackPoolFirstId = "SR5000";
    public const string PackPoolLastId = "SR8999";
    public const int PackBlockSize = 100;

    /// <summary>Discovery: a rule the codebase already implies.</summary>
    public const string SuggestionId = "SR9000";

    /// <summary>A rule file that can't be loaded.</summary>
    public const string InvalidRuleId = "SR9999";

    /// <summary>The folder that holds the default help pages (see <see cref="DefaultHelpUrl"/>).</summary>
    public const string HelpUrlBase = "https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/";

    /// <summary>The page every rule-file diagnostic shares: what such a diagnostic is and how to read, tune or switch off its rule.</summary>
    public const string RuleHelpPage = "rule.md";

    /// <summary>
    /// The help link a diagnostic gets when its rule has no <c>helpUrl</c>. <see cref="SuggestionId"/> and
    /// <see cref="InvalidRuleId"/> have their own pages (<c>.../SR9000.md</c>, <c>.../SR9999.md</c>); every other id
    /// comes from a rule file in the repo, so it links to the shared <c>.../rule.md</c>, which explains how to find that file.
    /// </summary>
    public static string DefaultHelpUrl(string id)
    {
        string normalized = Normalize(id);
        return HelpUrlBase + (normalized is SuggestionId or InvalidRuleId ? normalized + ".md" : RuleHelpPage);
    }

    /// <summary>Formats a pool number as an id, e.g. <c>42</c> → <c>SR0042</c>.</summary>
    public static string Format(int number) => Prefix + number.ToString("0000", CultureInfo.InvariantCulture);

    /// <summary>Parses <c>SR0042</c> (any case, surrounding whitespace ignored) to <c>42</c>.</summary>
    public static bool TryParse(string? id, out int number)
    {
        number = 0;
        string normalized = Normalize(id);
        if (normalized.Length != Prefix.Length + 4 || !normalized.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (char c in normalized.Substring(Prefix.Length))
        {
            if (c is < '0' or > '9')
            {
                return false;
            }
        }

        number = int.Parse(normalized.Substring(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>True when <paramref name="id"/> is an id a new repo, project or store rule may claim (<c>SR0001</c>-<c>SR4999</c>).</summary>
    public static bool IsInPool(string? id) => TryParse(id, out int number) && number is >= PoolFirst and <= PoolLast;

    /// <summary>True when <paramref name="id"/> is a rule pack's id (<c>SR5000</c>-<c>SR8999</c>).</summary>
    public static bool IsInPackPool(string? id) => TryParse(id, out int number) && number is >= PackPoolFirst and <= PackPoolLast;

    /// <summary>True for every id a rule file can have, a pack's included; the analyzer declares exactly these.</summary>
    public static bool IsRuleId(string? id) => TryParse(id, out int number) && number is >= PoolFirst and <= PackPoolLast;

    /// <summary>The block a pack id belongs to: <c>SR5042</c> is in block 5000.</summary>
    public static int PackBlockOf(string id) => TryParse(id, out int number) ? number - (number % PackBlockSize) : 0;

    /// <summary>True when <paramref name="id"/> is in the range new store rules take (<c>SR4000</c>-<c>SR4999</c>).</summary>
    public static bool IsInStorePool(string? id) => TryParse(id, out int number) && number is >= StorePoolFirst and <= PoolLast;

    /// <summary>The (first, last) pool numbers a new rule at <paramref name="store"/> layers takes its id from.</summary>
    public static (int First, int Last) RangeFor(bool store) => store ? (StorePoolFirst, PoolLast) : (PoolFirst, RepoPoolLast);

    /// <summary>
    /// The lowest id not in <paramref name="used"/> that a new rule at <paramref name="store"/> layers can take. When the
    /// range is full, its last id (which then fails as a duplicate, with a message saying so).
    /// </summary>
    public static string NextFree(ICollection<int> used, bool store)
    {
        (int first, int last) = RangeFor(store);
        int next = first;
        while (used.Contains(next) && next < last)
        {
            next++;
        }

        return Format(next);
    }

    /// <summary>Trimmed and upper-cased, the form diagnostics use.</summary>
    public static string Normalize(string? id) => (id ?? "").Trim().ToUpperInvariant();
}
