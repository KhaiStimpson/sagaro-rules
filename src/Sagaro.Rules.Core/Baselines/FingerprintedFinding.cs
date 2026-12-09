using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Core.Baselines;

/// <summary>A finding with the baseline entry that would record it.</summary>
public sealed class FingerprintedFinding
{
    public FingerprintedFinding(RuleFinding finding, BaselineEntry entry)
    {
        Finding = finding;
        Entry = entry;
    }

    public RuleFinding Finding { get; }

    public BaselineEntry Entry { get; }
}
