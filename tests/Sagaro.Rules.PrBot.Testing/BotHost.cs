using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Mining;
using Sagaro.Rules.PrBot.Webhooks;

namespace Sagaro.Rules.PrBot.Testing;

/// <summary>
/// The real bot (same startup as production) on an in-process TestServer, talking to a <see cref="FakeGitHubApi"/>.
/// Nothing leaves the process.
/// </summary>
public sealed class BotHost : IAsyncDisposable
{
    public const string Secret = "local-replay-secret";

    private readonly WebApplication _app;

    private BotHost(WebApplication app, FakeGitHubApi gitHub)
    {
        _app = app;
        GitHub = gitHub;
        Client = app.GetTestClient();
    }

    public FakeGitHubApi GitHub { get; }

    public HttpClient Client { get; }

    public WebhookQueue Queue => _app.Services.GetRequiredService<WebhookQueue>();

    /// <param name="gitHub">The fake GitHub the bot talks to.</param>
    /// <param name="settings">Extra <c>PrBot:*</c> settings, e.g. <c>["PrBot:MiningMinOccurrences"] = "2"</c>.</param>
    /// <param name="store">The mining store; in memory when null.</param>
    /// <param name="cancellationToken">Cancels startup.</param>
    public static async Task<BotHost> StartAsync(
        FakeGitHubApi gitHub,
        IReadOnlyDictionary<string, string?>? settings = null,
        ISuggestionStore? store = null,
        CancellationToken cancellationToken = default)
    {
        Dictionary<string, string?> config = new()
        {
            ["PrBot:WebhookSecret"] = Secret,
            ["PrBot:UseFakeGitHub"] = "true",
        };
        foreach (KeyValuePair<string, string?> setting in settings ?? new Dictionary<string, string?>())
        {
            config[setting.Key] = setting.Value;
        }

        WebApplicationBuilder builder = PrBotApp.CreateBuilder([], b =>
        {
            b.WebHost.UseTestServer();
            b.Configuration.AddInMemoryCollection(config);
            b.Logging.ClearProviders();
        });
        builder.Services.AddSingleton(gitHub);
        builder.Services.AddSingleton<IGitHubApi>(gitHub);
        if (store is not null)
        {
            builder.Services.AddSingleton(store);
        }

        WebApplication app = PrBotApp.Build(builder);
        await app.StartAsync(cancellationToken);
        return new BotHost(app, gitHub);
    }

    public static string Sign(string payload) => WebhookSignature.Sign(Secret, Encoding.UTF8.GetBytes(payload));

    /// <summary>Posts a webhook the way GitHub does; <paramref name="signature"/> defaults to a valid one (pass "" for none).</summary>
    public async Task<HttpResponseMessage> PostAsync(string eventName, string payload, string? deliveryId = null, string? signature = null, CancellationToken cancellationToken = default)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, WebhookEndpoints.WebhookPath)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-GitHub-Event", eventName);
        request.Headers.Add("X-GitHub-Delivery", deliveryId ?? Guid.NewGuid().ToString());
        request.Headers.Add("User-Agent", "GitHub-Hookshot/7f3c2a1");
        string header = signature ?? Sign(payload);
        if (header.Length > 0)
        {
            request.Headers.Add("X-Hub-Signature-256", header);
        }

        return await Client.SendAsync(request, cancellationToken);
    }

    /// <summary>Posts a signed webhook, waits until the bot has processed it, and returns what it made of it.</summary>
    public async Task<ProcessedDelivery?> DeliverAsync(string eventName, string payload, CancellationToken cancellationToken = default)
    {
        string deliveryId = Guid.NewGuid().ToString();
        using HttpResponseMessage response = await PostAsync(eventName, payload, deliveryId, null, cancellationToken);
        await Queue.WhenIdleAsync(cancellationToken);
        return Queue.Processed.LastOrDefault(p => p.DeliveryId == deliveryId);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
