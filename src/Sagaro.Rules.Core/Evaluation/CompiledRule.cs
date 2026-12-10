using System.Collections.Immutable;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>A loaded rule ready to run: its patterns (for <c>match</c> rules) and its scope.</summary>
public sealed class CompiledRule
{
    internal CompiledRule(Rule rule, ImmutableArray<CompiledPattern> patterns, CompiledScope scope)
    {
        Rule = rule;
        Patterns = patterns;
        Scope = scope;
    }

    public Rule Rule { get; }

    /// <summary>One per item of <c>match</c>, in order; empty for <c>require</c> and <c>forbid</c> rules.</summary>
    public ImmutableArray<CompiledPattern> Patterns { get; }

    /// <summary>The first (or only) pattern; null for <c>require</c> and <c>forbid</c> rules.</summary>
    public CompiledPattern? Pattern => Patterns.IsEmpty ? null : Patterns[0];

    public CompiledScope Scope { get; }
}
