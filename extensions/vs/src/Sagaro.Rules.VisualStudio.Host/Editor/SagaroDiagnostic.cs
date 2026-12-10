using System.Globalization;
using System.Text.RegularExpressions;

namespace Sagaro.Rules.VisualStudio.Host.Editor;

/// <summary>
/// Reads which Sagaro rule an Error List entry came from: its code (SR0001–SR4999; SR9xxx are discovery and rule-file
/// problems, not rules), or the id a store rule's message ends with: <c>... (SR4001, user store: repos/key/rules/x.yaml)</c>.
/// </summary>
public static class SagaroDiagnostic
{
    private static readonly Regex IdPattern = new(@"^SR(\d{4})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex StoreSuffix = new(
        @"\((SR\d{4}), user store: ([^()]+?)\)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>True for SR0001–SR4999.</summary>
    public static bool IsRuleId(string? code)
    {
        Match match = IdPattern.Match(code?.Trim() ?? "");
        if (!match.Success)
        {
            return false;
        }

        int number = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        return number is >= 1 and <= 4999;
    }

    /// <summary>The rule id for an Error List entry, upper case, or null when it isn't a Sagaro rule's diagnostic.</summary>
    public static string? RuleIdOf(string? errorCode, string? text)
    {
        if (IsRuleId(errorCode))
        {
            return errorCode!.Trim().ToUpperInvariant();
        }

        Match store = StoreSuffix.Match(text ?? "");
        return store.Success && IsRuleId(store.Groups[1].Value) ? store.Groups[1].Value.ToUpperInvariant() : null;
    }

    /// <summary>The store file a store rule's message names (relative to the store folder, forward slashes), or null.</summary>
    public static string? StorePathOf(string? text)
    {
        Match store = StoreSuffix.Match(text ?? "");
        return store.Success ? store.Groups[2].Value.Trim().Replace('\\', '/') : null;
    }
}
