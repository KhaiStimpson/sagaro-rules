using System.Text.Json.Serialization;

namespace Sagaro.Rules.Cli.PrScan;

/// <summary>
/// One pull request review comment, in the shape GitHub's REST API returns it
/// (<c>GET /repos/{owner}/{repo}/pulls/{number}/comments</c>); unknown fields are ignored. Format: docs/cli.md.
/// </summary>
internal sealed class ReviewComment
{
    [JsonPropertyName("body")]
    public string Body { get; set; } = "";

    [JsonPropertyName("path")]
    public string Path { get; set; } = "";

    /// <summary>The last commented line in <see cref="CommitId"/>'s version of the file; null when the comment is outdated.</summary>
    [JsonPropertyName("line")]
    public int? Line { get; set; }

    [JsonPropertyName("start_line")]
    public int? StartLine { get; set; }

    [JsonPropertyName("original_line")]
    public int? OriginalLine { get; set; }

    [JsonPropertyName("original_start_line")]
    public int? OriginalStartLine { get; set; }

    [JsonPropertyName("diff_hunk")]
    public string? DiffHunk { get; set; }

    [JsonPropertyName("user")]
    public ReviewUser? User { get; set; }

    [JsonPropertyName("pull_request_url")]
    public string? PullRequestUrl { get; set; }

    /// <summary>Not a GitHub field: lets a hand-made export give the PR number directly.</summary>
    [JsonPropertyName("pull_request_number")]
    public int? PullRequestNumber { get; set; }

    [JsonPropertyName("commit_id")]
    public string? CommitId { get; set; }

    [JsonPropertyName("original_commit_id")]
    public string? OriginalCommitId { get; set; }

    /// <summary>The PR number, from <see cref="PullRequestNumber"/> or the end of <see cref="PullRequestUrl"/>; 0 when unknown.</summary>
    public int PullRequest =>
        PullRequestNumber ?? (int.TryParse(PullRequestUrl?.TrimEnd('/').Split('/').LastOrDefault(), out int number) ? number : 0);
}
