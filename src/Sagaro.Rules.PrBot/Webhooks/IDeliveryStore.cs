namespace Sagaro.Rules.PrBot.Webhooks;

/// <summary>Remembers <c>X-GitHub-Delivery</c> ids so a redelivered webhook is processed once.</summary>
public interface IDeliveryStore
{
    /// <summary>True the first time <paramref name="deliveryId"/> is seen; false for a repeat.</summary>
    Task<bool> TryRecordAsync(string deliveryId, CancellationToken cancellationToken);

    /// <summary>Forgets a delivery that couldn't be queued, so GitHub's redelivery is processed.</summary>
    Task ForgetAsync(string deliveryId, CancellationToken cancellationToken);
}
