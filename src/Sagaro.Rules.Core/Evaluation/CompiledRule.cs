using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>A loaded rule ready to run: its pattern (for <c>match</c> rules) and its scope.</summary>
public sealed class CompiledRule
{
    internal CompiledRule(Rule rule, CompiledPattern? pattern, CompiledScope scope)
    {
        Rule = rule;
        Pattern = pattern;
        Scope = scope;
    }

    public Rule Rule { get; }

    /// <summary>Null for <c>require</c> and <c>forbid</c> rules.</summary>
    public CompiledPattern? Pattern { get; }

    public CompiledScope Scope { get; }
}
