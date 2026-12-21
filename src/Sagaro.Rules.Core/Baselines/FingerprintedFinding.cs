using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Core.Baselines;

/// <summary>A finding with the baseline entry that would record it.</summary>
public sealed class FingerprintedFinding(RuleFinding finding, BaselineEntry entry)
{
    public RuleFinding Finding { get; } = finding;

    public BaselineEntry Entry { get; } = entry;
}
