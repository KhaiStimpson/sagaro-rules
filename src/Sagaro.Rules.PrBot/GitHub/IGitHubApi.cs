namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>
/// The GitHub operations the bot needs. Expected failures (not found, conflict, forbidden, unavailable) are values;
/// exceptions mean a bug. Adapters: <see cref="GitHubRestApi"/> (REST, as the App) and <see cref="FakeGitHubApi"/>
/// (in memory). Both pass the same contract suite.
/// </summary>
public interface IGitHubApi
{
    /// <summary>A file's text at a branch name or commit sha.</summary>
    Task<GitHubResult<RepoFile>> GetFileAsync(GitHubRepo repo, string path, string gitRef, CancellationToken cancellationToken);

    /// <summary>The entries of a folder at a branch name or commit sha; not found when the folder doesn't exist.</summary>
    Task<GitHubResult<IReadOnlyList<RepoEntry>>> ListDirectoryAsync(GitHubRepo repo, string path, string gitRef, CancellationToken cancellationToken);

    Task<GitHubResult<PullRequestInfo>> GetPullRequestAsync(GitHubRepo repo, int number, CancellationToken cancellationToken);

    /// <summary>Branches whose name starts with <paramref name="prefix"/>, with the commit each points at.</summary>
    Task<GitHubResult<IReadOnlyList<GitRef>>> ListBranchesAsync(GitHubRepo repo, string prefix, CancellationToken cancellationToken);

    /// <summary>Creates <paramref name="branch"/> at <paramref name="sha"/>; a conflict when it already exists.</summary>
    Task<GitHubResult<GitRef>> CreateBranchAsync(GitHubRepo repo, string branch, string sha, CancellationToken cancellationToken);

    Task<GitHubResult<GitRef>> DeleteBranchAsync(GitHubRepo repo, GitRef branch, CancellationToken cancellationToken);

    /// <summary>Creates or updates one file on a branch as a new commit.</summary>
    Task<GitHubResult<FileCommit>> PutFileAsync(GitHubRepo repo, string branch, string path, string text, string message, CancellationToken cancellationToken);

    Task<GitHubResult<PullRequestInfo>> OpenPullRequestAsync(GitHubRepo repo, NewPullRequest request, CancellationToken cancellationToken);

    Task<GitHubResult<ReviewComment>> ReplyToReviewCommentAsync(GitHubRepo repo, int pullRequestNumber, long commentId, string body, CancellationToken cancellationToken);

    Task<GitHubResult<ReactionContent>> AddReactionAsync(GitHubRepo repo, long commentId, ReactionContent content, CancellationToken cancellationToken);

    /// <summary>Every review comment on a pull request, oldest first.</summary>
    Task<GitHubResult<IReadOnlyList<ReviewComment>>> ListReviewCommentsAsync(GitHubRepo repo, int pullRequestNumber, CancellationToken cancellationToken);

    /// <summary>Review comments on any pull request in the repo updated at or after <paramref name="since"/>, oldest first.</summary>
    Task<GitHubResult<IReadOnlyList<ReviewComment>>> ListReviewCommentsSinceAsync(GitHubRepo repo, DateTimeOffset since, CancellationToken cancellationToken);
}
