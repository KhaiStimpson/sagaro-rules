using Sagaro.Rules.Core.Examples;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Testing;

/// <summary>One rule's example run: passed, failed (with the reasons) or skipped (with why).</summary>
internal sealed class RuleTestOutcome(Rule rule, RuleTestStatus status, IReadOnlyList<string> reasons, string project)
{
    public Rule Rule { get; } = rule;

    public RuleTestStatus Status { get; } = status;

    public IReadOnlyList<string> Reasons { get; } = reasons;

    /// <summary>The project whose references the examples compiled against.</summary>
    public string Project { get; } = project;

    public static RuleTestOutcome From(RuleExampleResult result, string project) => result switch
    {
        { Skipped: true } => new(result.Rule, RuleTestStatus.Skipped, [result.SkipReason!], project),
        { Passed: true } => new(result.Rule, RuleTestStatus.Passed, [], project),
        _ => new(result.Rule, RuleTestStatus.Failed, [.. result.Failures.Select(f => f.Reason)], project),
    };
}
