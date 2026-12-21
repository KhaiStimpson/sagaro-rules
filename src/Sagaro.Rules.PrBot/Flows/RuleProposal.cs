using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>What to propose: the draft rule, its examples, the branch to target and how to write the PR body.</summary>
public sealed record RuleProposal(GitHubRepo Repo, string BaseBranch, RuleDraft Draft, RuleExamples? Examples, Func<ProposedRule, string> Body);

/// <summary>A rule file the bot is about to put in a PR: its id, title and path in the repo.</summary>
public sealed record ProposedRule(string Id, string Title, string Path);

public sealed record ProposalResult(ProposalStatus Status, ProposedRule? Rule = null, PullRequestInfo? PullRequest = null, ExistingRule? Existing = null, string? Error = null)
{
    public static ProposalResult Failed(string error) => new(ProposalStatus.Failed, Error: error);
}

public enum ProposalStatus
{
    Opened,

    /// <summary>An existing rule already covers it; no PR.</summary>
    AlreadyExists,

    Failed,
}

/// <summary>A rule already in the repo that covers what the reviewer asked for.</summary>
public sealed record ExistingRule(string Id, string Path, string Match);
