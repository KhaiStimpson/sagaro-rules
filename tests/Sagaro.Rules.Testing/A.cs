namespace Sagaro.Rules.Testing;

/// <summary>Entry point for test data builders: <c>A.Rule().WithId("SR0002").Matching("System.DateTime.Now")</c>.</summary>
public static class A
{
    public static RuleBuilder Rule() => new();

    public static BaselineBuilder Baseline() => new();
}
