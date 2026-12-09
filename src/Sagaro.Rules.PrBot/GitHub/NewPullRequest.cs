namespace Sagaro.Rules.PrBot.GitHub;

public sealed record NewPullRequest(string Title, string Body, string Head, string Base);
