using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Testing;

/// <summary>Something the bot did to the <see cref="FakeGitHubApi"/>, in order; replay prints these.</summary>
public sealed record FakeGitHubActivity(
    FakeGitHubActivityKind Kind,
    string? Branch = null,
    string? Sha = null,
    string? Path = null,
    string? Text = null,
    string? Message = null,
    PullRequestInfo? PullRequest = null,
    long? CommentId = null,
    ReactionContent? Reaction = null);

public enum FakeGitHubActivityKind
{
    BranchCreated,
    FileCommitted,
    PullRequestOpened,
    Replied,
    Reacted,
}
