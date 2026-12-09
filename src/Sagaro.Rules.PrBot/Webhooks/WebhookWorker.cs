namespace Sagaro.Rules.PrBot.Webhooks;

/// <summary>Processes queued deliveries one at a time, so two rule PRs never race for the same id.</summary>
public sealed partial class WebhookWorker(WebhookQueue queue, IServiceScopeFactory scopes, ILogger<WebhookWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (WebhookDelivery delivery in queue.Reader.ReadAllAsync(stoppingToken))
        {
            string outcome;
            try
            {
                await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                WebhookDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<WebhookDispatcher>();
                outcome = await dispatcher.DispatchAsync(delivery, stoppingToken);
                LogProcessed(logger, delivery.DeliveryId, delivery.EventName);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // The worker must survive a bug in one delivery; the exception is logged with its delivery id.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogFailed(logger, exception, delivery.DeliveryId, delivery.EventName);
                outcome = "Failed: the bot hit an unexpected error (logged with the delivery id).";
            }

            queue.Complete(delivery, outcome);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Processed delivery {DeliveryId} ({EventName})")]
    private static partial void LogProcessed(ILogger logger, string deliveryId, string eventName);

    [LoggerMessage(Level = LogLevel.Error, Message = "Delivery {DeliveryId} ({EventName}) failed")]
    private static partial void LogFailed(ILogger logger, Exception exception, string deliveryId, string eventName);
}
