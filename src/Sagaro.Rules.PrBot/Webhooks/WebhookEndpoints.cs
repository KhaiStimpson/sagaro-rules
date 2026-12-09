namespace Sagaro.Rules.PrBot.Webhooks;

public static partial class WebhookEndpoints
{
    public const string WebhookPath = "/api/github/webhooks";

    public static IEndpointRouteBuilder MapPrBotEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(WebhookPath, ReceiveAsync);
        app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));
        return app;
    }

    /// <summary>Verify, de-duplicate, queue, answer: the work happens in <see cref="WebhookWorker"/>.</summary>
    private static async Task<IResult> ReceiveAsync(
        HttpRequest request,
        WebhookSignature signature,
        IDeliveryStore deliveries,
        WebhookQueue queue,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggers.CreateLogger(typeof(WebhookEndpoints));
        using MemoryStream buffer = new();
        await request.Body.CopyToAsync(buffer, cancellationToken);
        byte[] body = buffer.ToArray();

        if (!signature.IsValid(body, request.Headers["X-Hub-Signature-256"].FirstOrDefault()))
        {
            LogSignatureRejected(logger);
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "The webhook signature is missing or wrong.");
        }

        string? eventName = request.Headers["X-GitHub-Event"].FirstOrDefault();
        string? deliveryId = request.Headers["X-GitHub-Delivery"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(eventName) || string.IsNullOrWhiteSpace(deliveryId))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "X-GitHub-Event and X-GitHub-Delivery are required.");
        }

        if (eventName == "ping")
        {
            return Results.Ok(new { delivery = deliveryId, status = "pong" });
        }

        if (!await deliveries.TryRecordAsync(deliveryId, cancellationToken))
        {
            LogDuplicate(logger, deliveryId);
            return Results.Ok(new { delivery = deliveryId, status = "duplicate" });
        }

        if (!queue.TryEnqueue(new WebhookDelivery(deliveryId, eventName, System.Text.Encoding.UTF8.GetString(body))))
        {
            await deliveries.ForgetAsync(deliveryId, cancellationToken);
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The bot is busy; GitHub can redeliver this webhook.");
        }

        LogQueued(logger, deliveryId, eventName);
        return Results.Accepted(value: new { delivery = deliveryId, status = "queued" });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected a webhook with a missing or wrong signature")]
    private static partial void LogSignatureRejected(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Ignored repeated delivery {DeliveryId}")]
    private static partial void LogDuplicate(ILogger logger, string deliveryId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Queued delivery {DeliveryId} ({EventName})")]
    private static partial void LogQueued(ILogger logger, string deliveryId, string eventName);
}
