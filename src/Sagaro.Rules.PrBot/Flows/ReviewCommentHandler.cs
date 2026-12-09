using Microsoft.Extensions.Options;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// Flows 1 and 2 (design 8.4): a new review comment with <c>/rule warn|error|info "message"</c> bans the code under it;
/// with a suggestion block (and <c>/rule replace</c> or a severity command) it becomes a replace rule. Either way the
/// bot opens a PR and replies with the link. Comments from bots, edits, deletions, comments without <c>/rule</c> and
/// comments on non-C# files are ignored.
/// </summary>
public sealed partial class ReviewCommentHandler(IGitHubApi github, RuleProposer proposer, IOptions<PrBotOptions> options, ILogger<ReviewCommentHandler> logger)
{
    private const int MaxTitleLength = 72;

    public async Task<string> HandleAsync(ReviewCommentEvent e, CancellationToken cancellationToken)
    {
        ReviewComment comment = e.Comment;
        if (e.Action != "created")
        {
            return $"Ignored: the comment was {e.Action}; only new comments are read.";
        }

        if (comment.User.IsBot || string.Equals(comment.User.Login, options.Value.BotLogin, StringComparison.OrdinalIgnoreCase))
        {
            return "Ignored: the comment is from a bot.";
        }

        CommentCommand command = CommentCommand.Parse(comment.Body);
        if (command.Kind == CommentCommandKind.None)
        {
            return command.Suggestion is null
                ? "Ignored: no /rule command."
                : "Ignored: a plain suggestion without /rule; it is mined when the pull request merges.";
        }

        if (!comment.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            return "Ignored: the comment isn't on a C# file.";
        }

        LogCommand(logger, e.Repo.FullName, comment.Id, command.Kind);
        await github.AddReactionAsync(e.Repo, comment.Id, ReactionContent.Eyes, cancellationToken);
        switch (command.Kind)
        {
            case CommentCommandKind.Invalid:
                await ReplyAsync(e, BotText.Help(command.Error), ReactionContent.Confused, cancellationToken);
                return "Replied with the commands the bot understands.";

            case CommentCommandKind.ReplaceWithoutSuggestion:
                await ReplyAsync(e, BotText.ReplaceNeedsSuggestion(), ReactionContent.Confused, cancellationToken);
                return "Replied: /rule replace needs a suggestion block.";
        }

        string gitRef = string.Equals(comment.Side, "LEFT", StringComparison.OrdinalIgnoreCase) ? e.PullRequest.Base.Sha : comment.CommitId;
        GitHubResult<RepoFile> file = await github.GetFileAsync(e.Repo, comment.Path, gitRef, cancellationToken);
        if (!file.IsSuccess)
        {
            await ReplyAsync(e, BotText.CouldNotRead(comment.Path, file.Error.Message), ReactionContent.Confused, cancellationToken);
            return "Replied: the file couldn't be read.";
        }

        return command.Kind == CommentCommandKind.Ban
            ? await BanAsync(e, command, file.Value.Text, cancellationToken)
            : await ReplaceAsync(e, command, file.Value.Text, cancellationToken);
    }

    private async Task<string> BanAsync(ReviewCommentEvent e, CommentCommand command, string fileText, CancellationToken cancellationToken)
    {
        ReviewComment comment = e.Comment;
        int start = BotText.StartLine(comment);
        int end = BotText.EndLine(comment);
        string message = command.Message!;
        string severity = command.Severity!;
        SemanticSource source = await SemanticSource.CompileAsync(comment.Path, fileText, cancellationToken);
        if (CodeUnderComment.Select(source, start, end, message, cancellationToken) is not { } selection)
        {
            await ReplyAsync(e, BotText.NothingToBan(start, end), ReactionContent.Confused, cancellationToken);
            return "Replied: there is no call, member access or new on those lines.";
        }

        RuleDraft draft = new()
        {
            Title = TitleFrom(message),
            Message = message,
            Severity = severity,
            Match = selection.Match,
            CreatedFrom = $"a review comment on {e.Repo.FullName}#{comment.PullRequestNumber}",
        };
        string lineText = string.Join("\n", fileText.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Skip(start - 1).Take(end - start + 1)).Trim();
        ProposalResult result = await proposer.ProposeAsync(
            new RuleProposal(e.Repo, e.PullRequest.Base.Name, draft, null, rule => BotText.BanBody(rule, comment, selection, severity, message, lineText)),
            cancellationToken);
        return await ReportAsync(e, result, (rule, pull) => BotText.BanOpened(rule, pull, selection, severity), "a /rule command", cancellationToken);
    }

    private async Task<string> ReplaceAsync(ReviewCommentEvent e, CommentCommand command, string fileText, CancellationToken cancellationToken)
    {
        ReviewComment comment = e.Comment;
        InferredRuleResult inferred = await SuggestionInference.InferAsync(
            comment.Path, fileText, BotText.StartLine(comment), BotText.EndLine(comment), command.Suggestion!, cancellationToken);
        if (inferred.Rule is not { } rule)
        {
            await ReplyAsync(e, BotText.CouldNotInfer(inferred.Error!), ReactionContent.Confused, cancellationToken);
            return "Replied: the suggestion couldn't become a rule.";
        }

        RuleDraft draft = rule.Draft;
        draft.Severity = command.Severity ?? draft.Severity;
        draft.Message = command.Message ?? draft.Message;
        draft.CreatedFrom = $"a review comment on {e.Repo.FullName}#{comment.PullRequestNumber}";
        ProposalResult result = await proposer.ProposeAsync(
            new RuleProposal(e.Repo, e.PullRequest.Base.Name, draft, new RuleExamples { Bad = rule.Before, Good = rule.After }, p => BotText.ReplaceBody(p, comment, rule)),
            cancellationToken);
        return await ReportAsync(e, result, (p, pull) => BotText.ReplaceOpened(p, pull, draft.Match, draft.Replace!), "a suggestion", cancellationToken);
    }

    private async Task<string> ReportAsync(
        ReviewCommentEvent e,
        ProposalResult result,
        Func<ProposedRule, PullRequestInfo, string> opened,
        string source,
        CancellationToken cancellationToken)
    {
        switch (result.Status)
        {
            case ProposalStatus.Opened:
                await ReplyAsync(e, opened(result.Rule!, result.PullRequest!), ReactionContent.Rocket, cancellationToken);
                return $"Opened rule PR #{result.PullRequest!.Number} ({result.Rule!.Id}) from {source}.";

            case ProposalStatus.AlreadyExists:
                await ReplyAsync(e, BotText.AlreadyExists(result.Existing!), ReactionContent.PlusOne, cancellationToken);
                return $"Replied: {result.Existing!.Id} already covers it, so no PR.";

            default:
                await ReplyAsync(e, BotText.Failed(result.Error!), ReactionContent.Confused, cancellationToken);
                return "Replied: no PR. " + result.Error;
        }
    }

    private async Task ReplyAsync(ReviewCommentEvent e, string body, ReactionContent reaction, CancellationToken cancellationToken)
    {
        GitHubResult<ReviewComment> reply = await github.ReplyToReviewCommentAsync(e.Repo, e.Comment.PullRequestNumber, e.Comment.Id, body, cancellationToken);
        if (!reply.IsSuccess)
        {
            LogReplyFailed(logger, e.Repo.FullName, e.Comment.Id, reply.Error.Kind);
        }

        await github.AddReactionAsync(e.Repo, e.Comment.Id, reaction, cancellationToken);
    }

    private static string TitleFrom(string message)
    {
        string title = message.Trim().TrimEnd('.', '!');
        if (title.Length <= MaxTitleLength)
        {
            return title;
        }

        int cut = title.LastIndexOf(' ', MaxTitleLength - 3);
        return title[..(cut > 20 ? cut : MaxTitleLength - 3)] + "...";
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Review comment {CommentId} in {Repository} has a {Kind} command")]
    private static partial void LogCommand(ILogger logger, string repository, long commentId, CommentCommandKind kind);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Couldn't reply to review comment {CommentId} in {Repository}: {ErrorKind}")]
    private static partial void LogReplyFailed(ILogger logger, string repository, long commentId, GitHubErrorKind errorKind);
}
