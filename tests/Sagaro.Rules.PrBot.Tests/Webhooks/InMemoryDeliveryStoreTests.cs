using Sagaro.Rules.PrBot.Webhooks;

namespace Sagaro.Rules.PrBot.Tests.Webhooks;

public sealed class InMemoryDeliveryStoreTests
{
    [Fact]
    public async Task Given_a_forgotten_delivery_that_is_recorded_again_When_older_ones_are_evicted_Then_it_is_still_known()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        InMemoryDeliveryStore store = new();
        await store.TryRecordAsync("retried", cancel);
        await store.ForgetAsync("retried", cancel);
        for (int i = 0; i < InMemoryDeliveryStore.Capacity - 1; i++)
        {
            await store.TryRecordAsync($"other-{i}", cancel);
        }

        await store.TryRecordAsync("retried", cancel);

        (await store.TryRecordAsync("retried", cancel)).ShouldBeFalse();
    }
}
