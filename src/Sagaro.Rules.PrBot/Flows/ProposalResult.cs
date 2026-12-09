using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Flows;

public sealed record ProposalResult(ProposalStatus Status, ProposedRule? Rule = null, PullRequestInfo? PullRequest = null, ExistingRule? Existing = null, string? Error = null)
{
    public static ProposalResult Failed(string error) => new(ProposalStatus.Failed, Error: error);
}
