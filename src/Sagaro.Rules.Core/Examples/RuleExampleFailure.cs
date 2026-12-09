namespace Sagaro.Rules.Core.Examples;

/// <summary>One failed example check, with the reason in plain words.</summary>
public sealed class RuleExampleFailure
{
    public RuleExampleFailure(RuleExampleKind example, string reason)
    {
        Example = example;
        Reason = reason;
    }

    public RuleExampleKind Example { get; }

    public string Reason { get; }

    public override string ToString() => Reason;
}
