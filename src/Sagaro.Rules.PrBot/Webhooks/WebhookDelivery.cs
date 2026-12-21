namespace Sagaro.Rules.PrBot.Webhooks;

/// <summary>A verified webhook waiting to be processed.</summary>
public sealed record WebhookDelivery(string DeliveryId, string EventName, string Payload);

/// <summary>What the bot made of one delivery, in one plain sentence.</summary>
public sealed record ProcessedDelivery(string DeliveryId, string EventName, string Outcome);
