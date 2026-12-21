namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>
/// A pull request review comment. <see cref="Line"/>/<see cref="StartLine"/> refer to <see cref="CommitId"/> and are null
/// once the comment is outdated; the <c>Original*</c> values always refer to <see cref="OriginalCommitId"/>.
/// <see cref="StartLine"/> is null for a single-line comment.
/// </summary>
public sealed record ReviewComment(
    long Id,
    int PullRequestNumber,
    string Body,
    string Path,
    int? Line,
    int? StartLine,
    int? OriginalLine,
    int? OriginalStartLine,
    string Side,
    string CommitId,
    string OriginalCommitId,
    Uri HtmlUrl,
    GitHubUser User,
    long? InReplyToId,
    DateTimeOffset CreatedAt)
{
    /// <summary>The first line commented on, falling back to the original lines once the comment is outdated.</summary>
    public int FirstLine => StartLine ?? Line ?? OriginalStartLine ?? OriginalLine ?? 1;

    /// <summary>The last line commented on; the same as <see cref="FirstLine"/> for a single-line comment.</summary>
    public int LastLine => Line ?? OriginalLine ?? FirstLine;
}
