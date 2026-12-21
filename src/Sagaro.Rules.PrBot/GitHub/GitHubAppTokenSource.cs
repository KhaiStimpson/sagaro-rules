using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>
/// Exchanges the App JWT for an installation token (<c>POST /app/installations/{id}/access_tokens</c>) and caches it
/// until five minutes before it expires.
/// </summary>
public sealed class GitHubAppTokenSource(IHttpClientFactory httpClients, GitHubAppCredentials credentials, TimeProvider timeProvider)
    : IInstallationTokenSource
{
    public const string HttpClientName = "github";

    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<long, AccessTokenJson> _tokens = new();

    public async Task<GitHubResult<string>> GetTokenAsync(long installationId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        if (_tokens.TryGetValue(installationId, out AccessTokenJson? cached) && cached.ExpiresAt - RefreshMargin > now)
        {
            return GitHubResult<string>.Success(cached.Token);
        }

        using HttpRequestMessage request = new(HttpMethod.Post, $"app/installations/{installationId.ToString(CultureInfo.InvariantCulture)}/access_tokens");
        GitHubRestApi.AddStandardHeaders(request);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", GitHubAppJwt.Create(credentials.AppId, credentials.PrivateKey, now));
        try
        {
            HttpClient http = httpClients.CreateClient(HttpClientName);
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return GitHubResult<string>.Failure(await GitHubRestApi.ErrorAsync(response, cancellationToken));
            }

            AccessTokenJson token = (await response.Content.ReadFromJsonAsync<AccessTokenJson>(GitHubJson.Options, cancellationToken))!;
            _tokens[installationId] = token;
            return GitHubResult<string>.Success(token.Token);
        }
        catch (Exception e) when (GitHubRestApi.IsUnreachable(e, cancellationToken))
        {
            return GitHubResult<string>.Failure(GitHubErrorKind.Unavailable, "GitHub could not be reached for an installation token.");
        }
        catch (JsonException)
        {
            return GitHubResult<string>.Failure(GitHubErrorKind.Invalid, "GitHub returned an installation token the bot doesn't understand.");
        }
    }
}
