using System.Text.RegularExpressions;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>
/// The placeholders a <c>forbid</c> or <c>require</c> rule's own <c>message</c> can use: <c>$symbol$</c>, <c>$namespace$</c>
/// and <c>$project$</c> for <c>forbid</c>; <c>$target$</c> and <c>$attributes$</c> for <c>require</c>.
/// </summary>
internal static class MessagePlaceholders
{
    private static readonly string[] ForbidNames = ["symbol", "namespace", "project"];
    private static readonly string[] RequireNames = ["target", "attributes"];

    /// <summary>What's wrong with <paramref name="rule"/>'s message placeholders, or null (always null for a match rule).</summary>
    public static string? Problem(Rule rule)
    {
        if (rule.Message is not { } message || rule.Kind == RuleKind.Match)
        {
            return null;
        }

        string kind = rule.Kind == RuleKind.Require ? "require" : "forbid";
        string[] valid = rule.Kind == RuleKind.Require ? RequireNames : ForbidNames;
        string? unknown = CompiledPattern.PlaceholderRegex.Matches(message).Cast<Match>()
            .Select(m => m.Groups[1].Value)
            .FirstOrDefault(name => !valid.Contains(name, StringComparer.Ordinal));
        if (unknown is null)
        {
            return null;
        }

        string names = string.Join(", ", valid.Take(valid.Length - 1).Select(n => "$" + n + "$")) + " and $" + valid[valid.Length - 1] + "$";
        return $"'message' uses ${unknown}$, which a {kind} rule doesn't have. A {kind} rule's message can use {names}.";
    }

    /// <summary>Fills each <c>$name$</c> that <paramref name="values"/> has; leaves the rest as written.</summary>
    public static string Fill(string template, IReadOnlyDictionary<string, string> values) =>
        CompiledPattern.PlaceholderRegex.Replace(template, m => m.Groups[2].Success || !values.TryGetValue(m.Groups[1].Value, out string? value) ? m.Value : value);
}
