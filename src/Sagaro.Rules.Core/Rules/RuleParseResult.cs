namespace Sagaro.Rules.Core.Rules;

/// <summary>The outcome of parsing one rule file: the rule (when it has an id) and any problems found.</summary>
public sealed class RuleParseResult
{
    public RuleParseResult(Rule? rule, IReadOnlyList<string> errors)
    {
        Rule = rule;
        Errors = errors;
    }

    /// <summary>Null when the file has no <c>id</c>; otherwise set even if <see cref="Errors"/> is not empty.</summary>
    public Rule? Rule { get; }

    public IReadOnlyList<string> Errors { get; }
}
