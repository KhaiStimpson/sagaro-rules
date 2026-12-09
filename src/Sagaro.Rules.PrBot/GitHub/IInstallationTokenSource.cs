namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>Installation access tokens for the REST adapter.</summary>
public interface IInstallationTokenSource
{
    Task<GitHubResult<string>> GetTokenAsync(long installationId, CancellationToken cancellationToken);
}
