using Sagaro.Rules.Core.Baselines;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Baselines;

/// <summary>One rule and its violations today, as baseline entries.</summary>
internal sealed class RuleViolations(Rule rule)
{
    public Rule Rule { get; } = rule;

    public List<BaselineEntry> Entries { get; } = [];

    /// <summary>The violations a build suppresses (<see cref="Workspace.Suppressions"/>): never recorded, and dropped from a baseline that has them.</summary>
    public List<BaselineEntry> Suppressed { get; } = [];
}
