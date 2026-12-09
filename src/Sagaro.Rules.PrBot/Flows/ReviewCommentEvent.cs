using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>A <c>pull_request_review_comment</c> webhook: <see cref="Action"/> is <c>created</c>, <c>edited</c> or <c>deleted</c>.</summary>
public sealed record ReviewCommentEvent(string Action, GitHubRepo Repo, PullRequestInfo PullRequest, ReviewComment Comment);
