using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>Is a suggestion already covered by a rule the repo has? Then there's nothing to suggest.</summary>
public static class SuggestionCoverage
{
    /// <summary>A rule with the same <c>match</c> pattern (whitespace, <c>global::</c> and a leading <c>System.</c> aside).</summary>
    public static bool HasRuleMatching(IEnumerable<Rule> rules, string match)
    {
        string wanted = Normalize(match);
        return rules.Any(r => r.Enabled && Normalize(r.Match) == wanted);
    }

    /// <summary>The wrapper's pattern, or any rule that already replaces with a call to the wrapper.</summary>
    public static bool CoversWrapper(IEnumerable<Rule> rules, Wrapper wrapper)
    {
        string call = "." + wrapper.WrapperMethod.Name + "(";
        return rules.Any(r => r.Enabled && r.Replace is { } replace && replace.IndexOf(call, StringComparison.Ordinal) >= 0)
            || HasRuleMatching(rules, wrapper.Match);
    }

    private static string Normalize(string pattern)
    {
        string compact = new(pattern.Where(c => !char.IsWhiteSpace(c)).ToArray());
        compact = compact.Replace("global::", "");
        foreach ((string from, string to) in new[] { ("System.String.", "string."), ("String.", "string."), ("System.", "") })
        {
            if (compact.StartsWith(from, StringComparison.Ordinal))
            {
                compact = to + compact.Substring(from.Length);
            }
        }

        return compact;
    }
}
