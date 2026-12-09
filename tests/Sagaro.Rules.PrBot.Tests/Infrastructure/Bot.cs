using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Webhooks;

namespace Sagaro.Rules.PrBot.Tests.Infrastructure;

/// <summary><see cref="BotHost"/> with the test's cancellation token passed through.</summary>
internal static class Bot
{
    public static Task<BotHost> StartAsync(FakeGitHubApi gitHub, IReadOnlyDictionary<string, string?>? settings = null) =>
        BotHost.StartAsync(gitHub, settings, null, TestContext.Current.CancellationToken);

    public static Task<ProcessedDelivery?> ReplayAsync(this BotHost bot, string eventName, string payload) =>
        bot.DeliverAsync(eventName, payload, TestContext.Current.CancellationToken);

    public static Task<HttpResponseMessage> SendWebhookAsync(this BotHost bot, string eventName, string payload, string? deliveryId = null, string? signature = null) =>
        bot.PostAsync(eventName, payload, deliveryId, signature, TestContext.Current.CancellationToken);
}
