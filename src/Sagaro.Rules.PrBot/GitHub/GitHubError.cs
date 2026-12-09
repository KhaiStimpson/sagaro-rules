namespace Sagaro.Rules.PrBot.GitHub;

public sealed record GitHubError(GitHubErrorKind Kind, string Message);
