using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>Is a suggestion already covered by a rule the repo has? Then there's nothing to suggest.</summary>
public static class SuggestionCoverage
{
    /// <summary>A rule with the same <c>match</c> pattern (whitespace, <c>global::</c> and a leading <c>System.</c> aside).</summary>
    public static bool HasRuleMatching(IEnumerable<Rule> rules, string match)
    {
        string wanted = Normalize(match);
        return rules.Any(r => r.Enabled && r.Matches.Any(m => Normalize(m) == wanted));
    }

    /// <summary>The wrapper's pattern, or any rule that already replaces with a call to the wrapper.</summary>
    public static bool CoversWrapper(IEnumerable<Rule> rules, Wrapper wrapper)
    {
        string call = "." + wrapper.WrapperMethod.Name + "(";
        return rules.Any(r => r.Enabled && r.Replace is { } replace && replace.IndexOf(call, StringComparison.Ordinal) >= 0)
            || HasRuleMatching(rules, wrapper.Match);
    }

    /// <summary>A <c>forbid</c> rule that already bans <paramref name="ns"/> (or a parent namespace) in <paramref name="project"/>.</summary>
    public static bool HasForbidRule(IEnumerable<Rule> rules, string project, string ns) =>
        rules.Any(r => r.Enabled
            && r.Forbid is { } forbid
            && forbid.Namespaces.Any(f => SymbolNames.IsNamespaceUnder(ns, f))
            && AppliesToProject(r, project));

    private static bool AppliesToProject(Rule rule, string project)
    {
        if (rule.Scope is null || rule.Scope.Projects.Count == 0)
        {
            return true;
        }

        return rule.Scope.Projects.Any(p => Glob.TryParse(p, out Glob? glob, out _) && glob!.IsMatch(project));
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
