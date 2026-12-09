using System.Globalization;
using Microsoft.Extensions.Options;
using Sagaro.Rules.Core.Inference;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Mining;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// Flow 3, repetition mining (design 8.4), incrementally: when a pull request merges, its reviewers' suggestion blocks
/// (without <c>/rule</c>; those were handled when posted) are added to the store and mined. A fix suggested at least
/// <see cref="PrBotOptions.MiningMinOccurrences"/> times by <see cref="PrBotOptions.MiningMinReviewers"/> reviewers,
/// and not proposed before, gets a rule PR with the evidence. <c>sagaro-rules pr-scan</c> is the batch version.
/// </summary>
public sealed partial class MergedPullRequestHandler(
    IGitHubApi github,
    ISuggestionStore store,
    RuleProposer proposer,
    IOptions<PrBotOptions> options,
    ILogger<MergedPullRequestHandler> logger)
{
    public async Task<string> HandleAsync(PullRequestEvent e, CancellationToken cancellationToken)
    {
        if (e.Action != "closed" || !e.PullRequest.Merged)
        {
            return "Ignored: only merged pull requests are mined.";
        }

        GitHubResult<IReadOnlyList<ReviewComment>> comments = await github.ListReviewCommentsAsync(e.Repo, e.PullRequest.Number, cancellationToken);
        if (!comments.IsSuccess)
        {
            return "Couldn't list the review comments: " + comments.Error.Message;
        }

        List<StoredSuggestion> collected = [];
        foreach (ReviewComment comment in comments.Value.Where(c => IsMinable(c)))
        {
            if (await CollectAsync(e.Repo, comment, cancellationToken) is { } suggestion)
            {
                collected.Add(suggestion);
            }
        }

        await store.AddAsync(collected, cancellationToken);
        LogCollected(logger, e.Repo.FullName, e.PullRequest.Number, collected.Count);

        List<string> opened = [];
        foreach ((SuggestionCluster cluster, List<StoredSuggestion> evidence) in await ClustersAsync(e.Repo, cancellationToken))
        {
            string key = cluster.CanonicalMatch + "\n=>\n" + cluster.CanonicalReplace;
            if (await store.WasProposedAsync(e.Repo.FullName, key, cancellationToken))
            {
                continue;
            }

            InferredRule inferred = await InferAsync(e.Repo, cluster, evidence[0], cancellationToken);
            inferred.Draft.CreatedFrom = $"{cluster.Count.ToString(CultureInfo.InvariantCulture)} review suggestions on {e.Repo.FullName}";
            ProposalResult result = await proposer.ProposeAsync(
                new RuleProposal(
                    e.Repo,
                    e.PullRequest.Base.Name,
                    inferred.Draft,
                    new RuleExamples { Bad = inferred.Before, Good = inferred.After },
                    rule => BotText.MinedBody(rule, cluster, evidence, inferred)),
                cancellationToken);
            if (result.Status != ProposalStatus.Failed)
            {
                await store.MarkProposedAsync(e.Repo.FullName, key, cancellationToken);
            }

            opened.Add(result.Status switch
            {
                ProposalStatus.Opened => $"opened rule PR #{result.PullRequest!.Number} ({result.Rule!.Id}: {cluster.Summary.ToLowerInvariant()})",
                ProposalStatus.AlreadyExists => $"{result.Existing!.Id} already covers a fix {cluster.Summary.ToLowerInvariant()}",
                _ => "couldn't propose a mined rule: " + result.Error,
            });
        }

        string collectedText = $"Collected {collected.Count.ToString(CultureInfo.InvariantCulture)} suggestion{(collected.Count == 1 ? "" : "s")} from #{e.PullRequest.Number.ToString(CultureInfo.InvariantCulture)}";
        return opened.Count == 0
            ? $"{collectedText}; no fix has been suggested {options.Value.MiningMinOccurrences.ToString(CultureInfo.InvariantCulture)} times by {options.Value.MiningMinReviewers.ToString(CultureInfo.InvariantCulture)} reviewers yet."
            : $"{collectedText}; {string.Join("; ", opened)}.";
    }

    private bool IsMinable(ReviewComment comment) =>
        !comment.User.IsBot
        && !string.Equals(comment.User.Login, options.Value.BotLogin, StringComparison.OrdinalIgnoreCase)
        && comment.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
        && comment.OriginalLine is not null
        && CommentCommand.Parse(comment.Body) is { Kind: CommentCommandKind.None, Suggestion: not null };

    private async Task<StoredSuggestion?> CollectAsync(GitHubRepo repo, ReviewComment comment, CancellationToken cancellationToken)
    {
        int end = comment.OriginalLine!.Value;
        int start = comment.OriginalStartLine ?? end;
        string suggestion = CommentCommand.Parse(comment.Body).Suggestion!;
        GitHubResult<RepoFile> file = await github.GetFileAsync(repo, comment.Path, comment.OriginalCommitId, cancellationToken);
        if (!file.IsSuccess)
        {
            return null;
        }

        SuggestionPairResult pair = SuggestionPairExtractor.FromFile(file.Value.Text, start, end, suggestion);
        return pair.Status != SuggestionPairStatus.Success
            ? null
            : new StoredSuggestion(
                repo.FullName,
                comment.Id,
                comment.PullRequestNumber,
                comment.Path,
                comment.OriginalCommitId,
                start,
                end,
                suggestion,
                pair.Before,
                pair.After,
                comment.User.Login,
                comment.HtmlUrl,
                comment.CreatedAt);
    }

    private async Task<List<(SuggestionCluster Cluster, List<StoredSuggestion> Evidence)>> ClustersAsync(GitHubRepo repo, CancellationToken cancellationToken)
    {
        IReadOnlyList<StoredSuggestion> stored = await store.ListAsync(repo.FullName, cancellationToken);
        List<(ReviewSuggestion Review, StoredSuggestion Stored)> pairs = [.. stored.Select(s =>
            (new ReviewSuggestion(s.Before, s.After, s.Reviewer, s.PullRequest, s.Path), s))];
        Dictionary<ReviewSuggestion, StoredSuggestion> byReview = new(ReferenceEqualityComparer.Instance);
        foreach ((ReviewSuggestion review, StoredSuggestion s) in pairs)
        {
            byReview[review] = s;
        }

        return [.. SuggestionMiner.Mine(pairs.Select(p => p.Review)).Clusters
            .Where(c => c.Count >= options.Value.MiningMinOccurrences && c.Reviewers.Count >= options.Value.MiningMinReviewers)
            .Select(c => (c, c.Suggestions.Select(s => byReview[s]).ToList()))];
    }

    /// <summary>The cluster's rule, re-inferred from its first suggestion with the file bound for types; the plain draft otherwise.</summary>
    private async Task<InferredRule> InferAsync(GitHubRepo repo, SuggestionCluster cluster, StoredSuggestion first, CancellationToken cancellationToken)
    {
        GitHubResult<RepoFile> file = await github.GetFileAsync(repo, first.Path, first.CommitSha, cancellationToken);
        if (file.IsSuccess)
        {
            InferredRuleResult result = await SuggestionInference.InferAsync(first.Path, file.Value.Text, first.StartLine, first.EndLine, first.Suggestion, cancellationToken);
            if (result.Rule is { } rule)
            {
                return rule;
            }
        }

        return new InferredRule(cluster.Draft, first.Before, first.After, [], false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Collected {Count} suggestions from #{Number} in {Repository}")]
    private static partial void LogCollected(ILogger logger, string repository, int number, int count);
}
