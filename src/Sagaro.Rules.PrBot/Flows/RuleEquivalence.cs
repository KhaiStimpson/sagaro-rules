using System.Text;
using System.Text.RegularExpressions;
using Sagaro.Rules.Core.Matching;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// Whether an existing rule already does what a new one would: the same <c>match</c> up to placeholder names, types and
/// whitespace, and (for a replace rule) the same <c>replace</c>. A ban is covered by any rule with the same match.
/// </summary>
public static class RuleEquivalence
{
    public static bool Covers(string existingMatch, string? existingReplace, string newMatch, string? newReplace)
    {
        Dictionary<string, string> existingNames = new(StringComparer.Ordinal);
        Dictionary<string, string> newNames = new(StringComparer.Ordinal);
        if (Canonical(existingMatch, existingNames) != Canonical(newMatch, newNames))
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(newReplace)
            || (existingReplace is not null && Canonical(existingReplace, existingNames) == Canonical(newReplace, newNames));
    }

    private static string Canonical(string pattern, Dictionary<string, string> names)
    {
        string renamed = CompiledPattern.PlaceholderRegex.Replace(pattern, m =>
        {
            string name = m.Groups[1].Value;
            if (!names.TryGetValue(name, out string? canonical))
            {
                canonical = "$p" + (names.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "$";
                names[name] = canonical;
            }

            return canonical;
        });
        StringBuilder sb = new(renamed.Length);
        foreach (char c in renamed.Where(c => !char.IsWhiteSpace(c)))
        {
            sb.Append(c);
        }

        return Regex.Replace(sb.ToString(), @"^global::|(?<=[^A-Za-z0-9_])global::", "", RegexOptions.CultureInvariant);
    }
}
