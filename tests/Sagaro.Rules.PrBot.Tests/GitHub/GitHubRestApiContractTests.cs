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
}
