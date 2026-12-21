namespace Sagaro.Rules.PrBot.Webhooks;

/// <summary>The last <see cref="Capacity"/> delivery ids, in memory (GitHub redelivers within hours, not weeks).</summary>
public sealed class InMemoryDeliveryStore : IDeliveryStore
{
    public const int Capacity = 10_000;

    private readonly Lock _gate = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private Queue<string> _order = new();

    public Task<bool> TryRecordAsync(string deliveryId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_seen.Add(deliveryId))
            {
                return Task.FromResult(false);
            }

            _order.Enqueue(deliveryId);
            if (_order.Count > Capacity)
            {
                _seen.Remove(_order.Dequeue());
            }

            return Task.FromResult(true);
        }
    }

    public Task ForgetAsync(string deliveryId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_seen.Remove(deliveryId))
            {
                _order = new Queue<string>(_order.Where(id => id != deliveryId));
            }

            return Task.CompletedTask;
        }
    }
}
