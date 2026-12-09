using System.Collections.Immutable;

namespace Sagaro.Rules.Core.Rules;

/// <summary>The effective rules after layering, plus every problem found on the way.</summary>
public sealed class RuleLoadResult
{
    public RuleLoadResult(ImmutableArray<Rule> rules, ImmutableArray<RuleLoadError> errors)
    {
        Rules = rules;
        Errors = errors;
    }

    public ImmutableArray<Rule> Rules { get; }

    public ImmutableArray<RuleLoadError> Errors { get; }
}
