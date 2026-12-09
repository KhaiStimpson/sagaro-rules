namespace Sagaro.Rules.PrBot.Webhooks;

/// <summary>A verified webhook waiting to be processed.</summary>
public sealed record WebhookDelivery(string DeliveryId, string EventName, string Payload);
