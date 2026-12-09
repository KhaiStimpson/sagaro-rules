using Microsoft.Extensions.Options;
using Sagaro.Rules.PrBot.Flows;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Mining;
using Sagaro.Rules.PrBot.Webhooks;

namespace Sagaro.Rules.PrBot;

/// <summary>Builds the bot; <see cref="Program"/>, the tests and tools/prbot-replay all start it the same way.</summary>
public static class PrBotApp
{
    /// <param name="args">Command-line arguments.</param>
    /// <param name="configure">Runs before services are added, e.g. to add configuration or use a test server.</param>
    public static WebApplicationBuilder CreateBuilder(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);
        AddPrBot(builder.Services, builder.Configuration);
        return builder;
    }

    public static WebApplication Build(WebApplicationBuilder builder)
    {
        WebApplication app = builder.Build();
        app.MapPrBotEndpoints();
        return app;
    }

    public static IServiceCollection AddPrBot(IServiceCollection services, IConfiguration configuration)
    {
        PrBotOptions settings = configuration.GetSection(PrBotOptions.Section).Get<PrBotOptions>() ?? new PrBotOptions();
        services.AddOptions<PrBotOptions>()
            .Bind(configuration.GetSection(PrBotOptions.Section))
            .Validate(o => !string.IsNullOrWhiteSpace(o.WebhookSecret), "PrBot:WebhookSecret must be set (the secret GitHub signs webhooks with).")
            .Validate(o => o.MiningMinOccurrences >= 1 && o.MiningMinReviewers >= 1, "PrBot mining thresholds must be at least 1.")
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<WebhookSignature>();
        services.AddSingleton<IDeliveryStore, InMemoryDeliveryStore>();
        services.AddSingleton<WebhookQueue>();
        services.AddHostedService<WebhookWorker>();
        services.AddScoped<WebhookDispatcher>();
        services.AddScoped<ReviewCommentHandler>();
        services.AddScoped<MergedPullRequestHandler>();
        services.AddScoped<RuleProposer>();

        if (string.IsNullOrWhiteSpace(settings.SuggestionStorePath))
        {
            services.AddSingleton<ISuggestionStore, InMemorySuggestionStore>();
        }
        else
        {
            services.AddSingleton<ISuggestionStore>(_ => new JsonFileSuggestionStore(settings.SuggestionStorePath));
        }

        if (settings.UseFakeGitHub)
        {
            services.AddSingleton(sp =>
            {
                FakeGitHubApi fake = new(sp.GetRequiredService<TimeProvider>());
                if (sp.GetRequiredService<IOptions<PrBotOptions>>().Value.FakeGitHubSeedPath is { Length: > 0 } seed)
                {
                    FakeGitHubSeed.Apply(fake, File.ReadAllText(seed));
                }

                return fake;
            });
            services.AddSingleton<IGitHubApi>(sp => sp.GetRequiredService<FakeGitHubApi>());
        }
        else
        {
            services.AddHttpClient(GitHubAppTokenSource.HttpClientName, (sp, http) =>
                http.BaseAddress = sp.GetRequiredService<IOptions<PrBotOptions>>().Value.GitHubApiUrl);
            services.AddSingleton(sp => GitHubAppCredentials.FromOptions(sp.GetRequiredService<IOptions<PrBotOptions>>().Value));
            services.AddSingleton<IInstallationTokenSource, GitHubAppTokenSource>();
            services.AddSingleton<IGitHubApi, GitHubRestApi>();
        }

        return services;
    }
}
