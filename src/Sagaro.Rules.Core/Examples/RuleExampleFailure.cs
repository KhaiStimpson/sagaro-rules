namespace Sagaro.Rules.Core.Examples;

/// <summary>One failed example check, with the reason in plain words.</summary>
public sealed class RuleExampleFailure(RuleExampleKind example, string reason)
{
    public RuleExampleKind Example { get; } = example;

    public string Reason { get; } = reason;

    public override string ToString() => Reason;
}
