using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>What to propose: the draft rule, its examples, the branch to target and how to write the PR body.</summary>
public sealed record RuleProposal(GitHubRepo Repo, string BaseBranch, RuleDraft Draft, RuleExamples? Examples, Func<ProposedRule, string> Body);
