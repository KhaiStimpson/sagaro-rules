using System.Collections.Immutable;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Examples;

/// <summary>The outcome of running one rule's examples.</summary>
public sealed class RuleExampleResult
{
    internal RuleExampleResult(Rule rule, ImmutableArray<RuleExampleFailure> failures, string? skipReason)
    {
        Rule = rule;
        Failures = failures;
        SkipReason = skipReason;
    }

    public Rule Rule { get; }

    public ImmutableArray<RuleExampleFailure> Failures { get; }

    /// <summary>Why nothing was checked (e.g. the rule has no examples); null when the examples ran.</summary>
    public string? SkipReason { get; }

    public bool Skipped => SkipReason is not null;

    public bool Passed => !Skipped && Failures.IsEmpty;
}
