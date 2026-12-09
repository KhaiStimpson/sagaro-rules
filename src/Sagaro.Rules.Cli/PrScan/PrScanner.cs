using System.Text.Json;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Cli.PrScan;

/// <summary>
/// Repetition mining over review comments: each <c>```suggestion</c> block becomes a before/after pair (from the file at
/// the commented commit when git has it, else from the comment's diff hunk), and <see cref="SuggestionMiner"/> clusters
/// the pairs that normalize to the same rule.
/// </summary>
internal static class PrScanner
{
    /// <summary>Parses a JSON array of review comments (or GitHub's paged arrays concatenated into one); null with the reason when it can't.</summary>
    public static (IReadOnlyList<ReviewComment>? Comments, string? Error) Parse(string json)
    {
        try
        {
            List<ReviewComment>? comments = JsonSerializer.Deserialize<List<ReviewComment>>(json);
            return comments is null ? (null, "The file is empty.") : (comments, null);
        }
        catch (JsonException e)
        {
            return (null, $"It isn't a JSON array of review comments: {e.Message}");
        }
    }

    /// <param name="comments">The review comments.</param>
    /// <param name="fileAt">The file's text at a commit (<c>git show commit:path</c>), or null when it isn't available.</param>
    public static PrScanResult Scan(IEnumerable<ReviewComment> comments, Func<string, string, string?> fileAt)
    {
        List<ReviewSuggestion> pairs = [];
        List<string> skipped = [];
        int withSuggestions = 0;
        int total = 0;
        foreach (ReviewComment comment in comments)
        {
            total++;
            IReadOnlyList<string> blocks = SuggestionBlocks.Extract(comment.Body);
            if (blocks.Count == 0)
            {
                continue;
            }

            withSuggestions++;
            foreach (string block in blocks)
            {
                SuggestionPairResult pair = Pair(comment, block, fileAt);
                if (pair.Status == SuggestionPairStatus.Success)
                {
                    pairs.Add(new ReviewSuggestion(pair.Before, pair.After, comment.User?.Login ?? "unknown", comment.PullRequest, comment.Path));
                }
                else
                {
                    skipped.Add($"PR #{comment.PullRequest} {comment.Path}: {pair.Error}");
                }
            }
        }

        SuggestionMiningResult mined = SuggestionMiner.Mine(pairs);
        skipped.AddRange(mined.Rejected.Select(r => $"PR #{r.Suggestion.PullRequest} {r.Suggestion.File}: {r.Reason}"));
        return new PrScanResult(total, withSuggestions, mined.Clusters, skipped);
    }

    private static SuggestionPairResult Pair(ReviewComment comment, string suggestion, Func<string, string, string?> fileAt)
    {
        (string? commit, int? start, int? end) = comment.Line is not null
            ? (comment.CommitId, comment.StartLine ?? comment.Line, comment.Line)
            : (comment.OriginalCommitId ?? comment.CommitId, comment.OriginalStartLine ?? comment.OriginalLine, comment.OriginalLine);
        if (commit is not null && start is not null && end is not null && fileAt(commit, comment.Path) is { } file)
        {
            SuggestionPairResult fromFile = SuggestionPairExtractor.FromFile(file, start.Value, end.Value, suggestion);
            if (fromFile.Status != SuggestionPairStatus.Invalid)
            {
                return fromFile;
            }
        }

        string? before = CommentedLines(comment.DiffHunk, start is null || end is null ? 1 : end.Value - start.Value + 1);
        return before is null
            ? SuggestionPairExtractor.FromSnippets("", suggestion)
            : SuggestionPairExtractor.FromSnippets(before, suggestion);
    }

    /// <summary>
    /// The commented lines from a diff hunk: GitHub's <c>diff_hunk</c> ends at the comment's last line, so the last
    /// <paramref name="count"/> lines of the new side (context and added lines) are what the suggestion replaces.
    /// </summary>
    public static string? CommentedLines(string? diffHunk, int count)
    {
        if (string.IsNullOrEmpty(diffHunk))
        {
            return null;
        }

        List<string> newSide = [.. diffHunk.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Where(l => !l.StartsWith("@@", StringComparison.Ordinal) && !l.StartsWith('-') && !l.StartsWith('\\'))
            .Select(l => l.Length > 0 ? l[1..] : l)];
        return newSide.Count == 0 ? null : string.Join("\n", newSide.Skip(Math.Max(0, newSide.Count - Math.Max(1, count))));
    }
}
