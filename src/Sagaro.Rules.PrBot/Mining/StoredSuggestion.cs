namespace Sagaro.Rules.PrBot.Mining;

/// <summary>
/// A suggestion from a merged pull request, kept for repetition mining: where it was (commit, lines), the raw
/// suggestion block, the minimal before/after pair and who suggested it.
/// </summary>
public sealed record StoredSuggestion(
    string Repository,
    long CommentId,
    int PullRequest,
    string Path,
    string CommitSha,
    int StartLine,
    int EndLine,
    string Suggestion,
    string Before,
    string After,
    string Reviewer,
    Uri CommentUrl,
    DateTimeOffset CreatedAt);
