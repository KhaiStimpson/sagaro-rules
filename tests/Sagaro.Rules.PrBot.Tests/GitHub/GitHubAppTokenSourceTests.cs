using System.Security.Cryptography;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Tests.Infrastructure;

namespace Sagaro.Rules.PrBot.Tests.GitHub;

public sealed class GitHubAppTokenSourceTests : IDisposable
{
    private const string AppId = "1012345";

    private readonly RSA _key = RSA.Create(2048);
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));

    public void Dispose() => _key.Dispose();

    [Fact]
    public async Task Given_a_fresh_installation_token_When_asked_again_Then_the_cached_token_is_reused()
    {
        (GitHubAppTokenSource tokens, GitHubRestStub stub) = Create();
        GitHubResult<string> first = await tokens.GetTokenAsync(48151623, TestContext.Current.CancellationToken);

        GitHubResult<string> second = await tokens.GetTokenAsync(48151623, TestContext.Current.CancellationToken);

        (second.Value, stub.TokenRequests).ShouldBe((first.Value, 1));
    }

    [Fact]
    public async Task Given_a_token_about_to_expire_When_asked_Then_a_new_one_is_requested()
    {
        (GitHubAppTokenSource tokens, GitHubRestStub stub) = Create();
        GitHubResult<string> first = await tokens.GetTokenAsync(48151623, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(56));

        GitHubResult<string> second = await tokens.GetTokenAsync(48151623, TestContext.Current.CancellationToken);

        (second.Value == first.Value, stub.TokenRequests).ShouldBe((false, 2));
    }

    [Fact]
    public async Task Given_a_jwt_signed_with_the_wrong_key_When_exchanged_Then_the_result_is_forbidden()
    {
        using RSA otherKey = RSA.Create(2048);
        GitHubRestStub stub = new(new FakeGitHubApi(_time), otherKey, AppId, _time);
        GitHubAppTokenSource tokens = new(new StubHttpClientFactory(stub), new GitHubAppCredentials(AppId, _key), _time);

        GitHubResult<string> token = await tokens.GetTokenAsync(48151623, TestContext.Current.CancellationToken);

        token.Error.ShouldNotBeNull().Kind.ShouldBe(GitHubErrorKind.Forbidden);
    }

    private (GitHubAppTokenSource Tokens, GitHubRestStub Stub) Create()
    {
        GitHubRestStub stub = new(new FakeGitHubApi(_time), _key, AppId, _time);
        return (new GitHubAppTokenSource(new StubHttpClientFactory(stub), new GitHubAppCredentials(AppId, _key), _time), stub);
    }
}
