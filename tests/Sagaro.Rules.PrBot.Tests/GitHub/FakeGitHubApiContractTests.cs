using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Tests.GitHub;

public sealed class FakeGitHubApiContractTests : GitHubApiContract
{
    protected override IGitHubApi CreateAdapter(FakeGitHubApi backing, TimeProvider time) => backing;
}
