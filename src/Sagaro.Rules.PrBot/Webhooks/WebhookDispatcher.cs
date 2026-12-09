using System.Text.Json;
using Sagaro.Rules.PrBot.Flows;
using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Webhooks;

/// <summary>Routes a delivery to its flow and returns what happened, in one sentence.</summary>
public sealed partial class WebhookDispatcher(ReviewCommentHandler comments, MergedPullRequestHandler merged, ILogger<WebhookDispatcher> logger)
{
    public async Task<string> DispatchAsync(WebhookDelivery delivery, CancellationToken cancellationToken)
    {
        try
        {
            switch (delivery.EventName)
            {
                case "pull_request_review_comment":
                    ReviewCommentEventJson comment = Parse<ReviewCommentEventJson>(delivery.Payload);
                    return await comments.HandleAsync(
                        new ReviewCommentEvent(comment.Action, Repo(comment.Repository, comment.Installation), comment.PullRequest.ToModel(), comment.Comment.ToModel()),
                        cancellationToken);

                case "pull_request":
                    PullRequestEventJson pull = Parse<PullRequestEventJson>(delivery.Payload);
                    return await merged.HandleAsync(
                        new PullRequestEvent(pull.Action, Repo(pull.Repository, pull.Installation), pull.PullRequest.ToModel()),
                        cancellationToken);

                case "installation" or "installation_repositories":
                    return "Noted the installation change; there is nothing to set up.";

                default:
                    return $"Ignored: the bot doesn't act on {delivery.EventName} events.";
            }
        }
        catch (JsonException exception)
        {
            LogUnreadablePayload(logger, exception, delivery.DeliveryId, delivery.EventName);
            return "Ignored: the payload isn't a GitHub webhook the bot understands.";
        }
    }

    private static T Parse<T>(string payload) =>
        JsonSerializer.Deserialize<T>(payload, GitHubJson.Options) ?? throw new JsonException("The payload is empty.");

    private static GitHubRepo Repo(RepositoryJson repository, InstallationJson? installation) =>
        new(installation?.Id ?? 0, repository.Owner.Login, repository.Name);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Delivery {DeliveryId} ({EventName}) has a payload the bot can't read")]
    private static partial void LogUnreadablePayload(ILogger logger, Exception exception, string deliveryId, string eventName);
}
