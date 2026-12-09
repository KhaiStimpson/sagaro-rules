namespace Sagaro.Rules.PrBot.Flows;

/// <summary>The inferred rule, or why the suggestion can't become one (phrased for a reply).</summary>
public sealed record InferredRuleResult(InferredRule? Rule, string? Error);
