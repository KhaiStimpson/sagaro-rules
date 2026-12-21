using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Tests.Infrastructure;

namespace Sagaro.Rules.PrBot.Tests.GitHub;

/// <summary>The REST adapter, with real JWT signing and token exchange, against the local REST stub.</summary>
public sealed class GitHubRestApiContractTests : GitHubApiContract, IDisposable
{
    private const string AppId = "1012345";

    private readonly RSA _key = RSA.Create(2048);

    public void Dispose() => _key.Dispose();

    protected override IGitHubApi CreateAdapter(FakeGitHubApi backing, TimeProvider time)
    {
        StubHttpClientFactory http = new(new GitHubRestStub(backing, _key, AppId, time));
        GitHubAppTokenSource tokens = new(http, new GitHubAppCredentials(AppId, _key), time);
        return new GitHubRestApi(http, tokens, NullLogger<GitHubRestApi>.Instance);
    }

    [Fact]
    public async Task Given_github_doesnt_answer_in_time_When_called_Then_the_result_is_unavailable()
    {
        FakeGitHubApi backing = new();
        StubHttpClientFactory reachable = new(new GitHubRestStub(backing, _key, AppId, TimeProvider.System));
        StubHttpClientFactory slow = new(new TimingOutHandler());
        GitHubAppTokenSource tokens = new(reachable, new GitHubAppCredentials(AppId, _key), TimeProvider.System);
        GitHubAppTokenSource slowTokens = new(slow, new GitHubAppCredentials(AppId, _key), TimeProvider.System);

        (await new GitHubRestApi(slow, tokens, NullLogger<GitHubRestApi>.Instance).ListBranchesAsync(Repo, "x", Cancel)).Error!.Kind.ShouldBe(GitHubErrorKind.Unavailable);
        (await slowTokens.GetTokenAsync(Repo.InstallationId, Cancel)).Error!.Kind.ShouldBe(GitHubErrorKind.Unavailable);
    }

    /// <summary>What HttpClient throws when its timeout passes.</summary>
    private sealed class TimingOutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new TaskCanceledException("timed out", new TimeoutException());
    }
}
