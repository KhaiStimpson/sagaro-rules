namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>A repository the App is installed on; the installation id travels with it so the adapter can get a token.</summary>
public sealed record GitHubRepo(long InstallationId, string Owner, string Name)
{
    public string FullName => $"{Owner}/{Name}";
}
