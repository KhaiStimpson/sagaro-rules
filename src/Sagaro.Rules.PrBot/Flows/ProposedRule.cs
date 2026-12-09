namespace Sagaro.Rules.PrBot.Flows;

/// <summary>A rule file the bot is about to put in a PR: its id, path in the repo, branch and YAML.</summary>
public sealed record ProposedRule(string Id, string Title, string Path, string Branch, string BaseBranch, string Yaml);
