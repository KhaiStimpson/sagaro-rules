using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>A <c>pull_request</c> webhook; the bot acts on <c>closed</c> with <see cref="PullRequestInfo.Merged"/> set.</summary>
public sealed record PullRequestEvent(string Action, GitHubRepo Repo, PullRequestInfo PullRequest);
