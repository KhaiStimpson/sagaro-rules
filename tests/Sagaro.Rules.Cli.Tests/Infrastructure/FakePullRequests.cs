using Sagaro.Rules.Cli.Git;

namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>Records what <c>promote --pr</c> would open, instead of calling git and gh.</summary>
internal sealed class FakePullRequests : IRulePullRequests
{
    public List<RulePullRequest> Opened { get; } = [];

    public Task<(string? Url, string? Error)> OpenAsync(RulePullRequest request, CancellationToken cancellationToken)
    {
        Opened.Add(request);
        return Task.FromResult<(string?, string?)>(("https://github.com/contoso/shop/pull/7", null));
    }
}
