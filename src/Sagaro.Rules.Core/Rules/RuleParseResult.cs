namespace Sagaro.Rules.Core.Rules;

/// <summary>The outcome of parsing one rule file: the rule (when it has an id) and any problems found.</summary>
public sealed class RuleParseResult(Rule? rule, IReadOnlyList<RuleLoadError> errors)
{
    /// <summary>Null when the file has no <c>id</c>; otherwise set even if <see cref="Errors"/> is not empty.</summary>
    public Rule? Rule { get; } = rule;

    /// <summary>Every problem, including warnings (<see cref="RuleLoadError.IsWarning"/>) that don't stop the rule loading.</summary>
    public IReadOnlyList<RuleLoadError> Errors { get; } = errors;

    /// <summary>True when there is a problem that stops the rule from running.</summary>
    public bool HasFatalErrors => Errors.Any(e => !e.IsWarning);
}
