using System.Collections.Immutable;

namespace Sagaro.Rules.Core.Rules;

/// <summary>The effective rules after layering, plus every problem found on the way.</summary>
public sealed class RuleLoadResult
{
    public RuleLoadResult(ImmutableArray<Rule> rules, ImmutableArray<RuleLoadError> errors)
        : this(rules, errors, ImmutableArray<RuleShadowing>.Empty, ImmutableArray<Rule>.Empty)
    {
    }

    public RuleLoadResult(ImmutableArray<Rule> rules, ImmutableArray<RuleLoadError> errors, ImmutableArray<RuleShadowing> shadowed, ImmutableArray<Rule> all)
    {
        Rules = rules;
        Errors = errors;
        Shadowed = shadowed;
        All = all;
    }

    public ImmutableArray<Rule> Rules { get; }

    public ImmutableArray<RuleLoadError> Errors { get; }

    /// <summary>Store rules hidden by a repo or project rule (same id, or the same rule).</summary>
    public ImmutableArray<RuleShadowing> Shadowed { get; }

    /// <summary>Every rule file that parsed, effective or not, with its <see cref="Rule.Layer"/> set.</summary>
    public ImmutableArray<Rule> All { get; }
}
