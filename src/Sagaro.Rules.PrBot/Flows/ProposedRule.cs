namespace Sagaro.Rules.PrBot.Flows;

/// <summary>A rule file the bot is about to put in a PR: its id, title and path in the repo.</summary>
public sealed record ProposedRule(string Id, string Title, string Path);
