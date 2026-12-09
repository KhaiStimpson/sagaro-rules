using System.Threading.Channels;

namespace Sagaro.Rules.PrBot.Webhooks;

/// <summary>
/// Verified deliveries waiting for <see cref="WebhookWorker"/>, so the endpoint answers GitHub at once (GitHub gives up
/// after 10 s). Also keeps the last outcomes, and lets tests and the replay tool wait until everything is processed.
/// </summary>
public sealed class WebhookQueue
{
    public const int Capacity = 500;
    private const int JournalSize = 200;

    private readonly Channel<WebhookDelivery> _channel = Channel.CreateBounded<WebhookDelivery>(
        new BoundedChannelOptions(Capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });

    private readonly Lock _gate = new();
    private readonly List<ProcessedDelivery> _journal = [];
    private int _pending;
    private TaskCompletionSource _idle = Idle();

    public ChannelReader<WebhookDelivery> Reader => _channel.Reader;

    /// <summary>The most recent outcomes, oldest first.</summary>
    public IReadOnlyList<ProcessedDelivery> Processed
    {
        get
        {
            lock (_gate)
            {
                return [.. _journal];
            }
        }
    }

    /// <summary>False when the queue is full.</summary>
    public bool TryEnqueue(WebhookDelivery delivery)
    {
        lock (_gate)
        {
            if (!_channel.Writer.TryWrite(delivery))
            {
                return false;
            }

            if (_pending++ == 0)
            {
                _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            return true;
        }
    }

    public void Complete(WebhookDelivery delivery, string outcome)
    {
        lock (_gate)
        {
            _journal.Add(new ProcessedDelivery(delivery.DeliveryId, delivery.EventName, outcome));
            if (_journal.Count > JournalSize)
            {
                _journal.RemoveAt(0);
            }

            if (--_pending == 0)
            {
                _idle.TrySetResult();
            }
        }
    }

    /// <summary>Completes when every queued delivery has been processed.</summary>
    public Task WhenIdleAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return _idle.Task.WaitAsync(cancellationToken);
        }
    }

    private static TaskCompletionSource Idle()
    {
        TaskCompletionSource idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
        idle.SetResult();
        return idle;
    }
}
