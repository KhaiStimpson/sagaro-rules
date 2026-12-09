namespace Sagaro.Rules.PrBot;

/// <summary>
/// Settings from the <c>PrBot</c> configuration section (or <c>PrBot__*</c> environment variables). The private key and
/// webhook secret are secrets: they are never logged.
/// </summary>
public sealed class PrBotOptions
{
    public const string Section = "PrBot";

    /// <summary>The GitHub App's id (the JWT issuer).</summary>
    public string AppId { get; set; } = "";

    /// <summary>Path to the App's private key (.pem); <see cref="PrivateKeyPem"/> wins when both are set.</summary>
    public string? PrivateKeyPath { get; set; }

    public string? PrivateKeyPem { get; set; }

    /// <summary>The webhook secret GitHub signs deliveries with (<c>X-Hub-Signature-256</c>).</summary>
    public string WebhookSecret { get; set; } = "";

    /// <summary>The App's own login; its comments are always ignored (any <c>[bot]</c> account is, too).</summary>
    public string BotLogin { get; set; } = "sagaro-rules[bot]";

    /// <summary>Where new rules go, relative to the repo root.</summary>
    public string RulesFolder { get; set; } = ".sagaro/rules";

    public string BranchPrefix { get; set; } = "sagaro-rules/";

    /// <summary>Repetition mining: how many times a fix must be suggested before the bot proposes a rule.</summary>
    public int MiningMinOccurrences { get; set; } = 3;

    /// <summary>Repetition mining: by how many different reviewers.</summary>
    public int MiningMinReviewers { get; set; } = 2;

    /// <summary>JSON file for mined suggestions; in memory when not set.</summary>
    public string? SuggestionStorePath { get; set; }

    public Uri GitHubApiUrl { get; set; } = new("https://api.github.com/");

    /// <summary>Run against an in-memory GitHub (local runs and demos); nothing is sent to GitHub.</summary>
    public bool UseFakeGitHub { get; set; }

    /// <summary>With <see cref="UseFakeGitHub"/>: a seed file of repos, pull requests and comments.</summary>
    public string? FakeGitHubSeedPath { get; set; }
}
