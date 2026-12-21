using Sagaro.Rules.Cli.PrScan;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Cli.Mcp;

/// <summary>The <c>mine_reviews</c> tool: review comments as ready rule drafts, plus what the model has to group itself.</summary>
internal static class ReviewMining
{
    /// <summary>Pasted comments, one per paragraph or bullet: nothing to cluster, so they are only listed.</summary>
    public static object FromText(string text)
    {
        List<string> items = [.. text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split(["\n\n", "\n- ", "\n* "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(i => i.TrimStart('-', '*', ' '))
            .Where(i => i.Length > 0)];
        return new
        {
            source = "text",
            comments = items.Select(i => new { body = i, command = Command(i) }),
            clusters = System.Array.Empty<object>(),
            next = "Group the comments that ask for the same change, then for each group: infer_rule (before/after) or a match pattern, preview_matches, run_examples, create_rule.",
        };
    }

    /// <summary>GitHub's review comments; <paramref name="repository"/> is the clone the commented files are read from.</summary>
    public static object FromJson(string json, string repository)
    {
        (IReadOnlyList<ReviewComment>? comments, string? error) = PrScanner.Parse(json);
        if (comments is null)
        {
            return new ToolFailure(error!);
        }

        PrScanResult result = PrScanner.Scan(comments, new GitFiles(repository).FileAt);
        return new
        {
            source = "reviewComments",
            total = result.Comments,
            withSuggestions = result.CommentsWithSuggestions,
            clusters = result.Clusters.Select((c, i) => new
            {
                number = i + 1,
                summary = c.Summary,
                c.Reviewers,
                pullRequests = c.Suggestions.Select(s => s.PullRequest).Distinct(),
                before = c.Suggestions[0].Before,
                after = c.Suggestions[0].After,
                draft = ProtocolMapper.FromDraft(c.Draft),
            }),
            comments = comments.Where(c => SuggestionBlocks.Extract(c.Body).Count == 0).Select(c => new
            {
                reviewer = c.User?.Login,
                pullRequest = c.PullRequest,
                file = c.Path,
                line = c.Line ?? c.OriginalLine,
                code = PrScanner.CommentedLines(c.DiffHunk, 1),
                body = c.Body,
                command = Command(c.Body),
            }),
            skipped = result.Skipped,
            next = "Clusters are ready drafts. Group the other comments that ask for the same change and draft a rule per group (match/replace, require or forbid). For every draft: preview_matches, run_examples, then create_rule.",
        };
    }

    private static object? Command(string body) =>
        RuleCommandParser.Parse(body) is { IsCommand: true } parsed
            ? new { severity = parsed.Command?.Severity, message = parsed.Command?.Message, error = parsed.Error }
            : null;
}
