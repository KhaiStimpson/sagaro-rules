namespace Sagaro.Rules.PrBot.Flows;

/// <summary>A rule already in the repo that covers what the reviewer asked for.</summary>
public sealed record ExistingRule(string Id, string Path, string Match);
