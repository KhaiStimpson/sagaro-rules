using System.Globalization;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Roslyn needs every diagnostic id declared before rule files are read, so the engine declares a
/// fixed pool (SR0001..SR4999) that repo and project rules claim ids from. Per-rule ids keep
/// .editorconfig overrides, #pragma and NoWarn working as developers expect.
/// </summary>
public static class RuleIds
{
    public const string Prefix = "SR";
    public const int PoolFirst = 1;
    public const int PoolLast = 4999;
    public const string PoolFirstId = "SR0001";
    public const string PoolLastId = "SR4999";

    /// <summary>Discovery: a rule the codebase already implies.</summary>
    public const string SuggestionId = "SR9000";

    /// <summary>A rule file that can't be loaded.</summary>
    public const string InvalidRuleId = "SR9999";

    /// <summary>Where each id's default help page lives: append the id and <c>.md</c> (see <see cref="DefaultHelpUrl"/>).</summary>
    public const string HelpUrlBase = "https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/";

    /// <summary>The help link a diagnostic gets when its rule has no <c>helpUrl</c>, e.g. <c>.../docs/diagnostics/SR0001.md</c>.</summary>
    public static string DefaultHelpUrl(string id) => HelpUrlBase + Normalize(id) + ".md";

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

    /// <summary>True when <paramref name="id"/> is one of the ids repo and project rules may claim.</summary>
    public static bool IsInPool(string? id) => TryParse(id, out int number) && number is >= PoolFirst and <= PoolLast;

    /// <summary>Trimmed and upper-cased, the form diagnostics use.</summary>
    public static string Normalize(string? id) => (id ?? "").Trim().ToUpperInvariant();
}
