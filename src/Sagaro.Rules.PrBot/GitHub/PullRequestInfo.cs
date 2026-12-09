namespace Sagaro.Rules.PrBot.GitHub;

public sealed record PullRequestInfo(int Number, string Title, string Body, Uri HtmlUrl, GitRef Head, GitRef Base, bool Merged);
