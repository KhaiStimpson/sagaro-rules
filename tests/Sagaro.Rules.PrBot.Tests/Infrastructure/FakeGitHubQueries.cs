using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Tests.Infrastructure;

/// <summary>What the bot did to the fake GitHub, read the way the tests talk about it.</summary>
internal static class FakeGitHubQueries
{
    public static IReadOnlyList<PullRequestInfo> OpenedPullRequests(this FakeGitHubApi github) =>
        [.. github.ActivityOf(FakeGitHubActivityKind.PullRequestOpened).Select(a => a.PullRequest!)];

    public static IReadOnlyList<string> Replies(this FakeGitHubApi github) =>
        [.. github.ActivityOf(FakeGitHubActivityKind.Replied).Select(a => a.Text!)];

    public static IReadOnlyList<ReactionContent> Reactions(this FakeGitHubApi github) =>
        [.. github.ActivityOf(FakeGitHubActivityKind.Reacted).Select(a => a.Reaction!.Value)];

    public static IReadOnlyList<FakeGitHubActivity> Commits(this FakeGitHubApi github) => github.ActivityOf(FakeGitHubActivityKind.FileCommitted);

    public static IReadOnlyList<string> CreatedBranches(this FakeGitHubApi github) =>
        [.. github.ActivityOf(FakeGitHubActivityKind.BranchCreated).Select(a => a.Branch!)];

    /// <summary>The single rule file the bot committed, parsed.</summary>
    public static Rule CommittedRule(this FakeGitHubApi github)
    {
        FakeGitHubActivity commit = github.Commits().ShouldHaveSingleItem();
        RuleParseResult parsed = RuleParser.Parse(commit.Path!, commit.Text!);
        parsed.Errors.ShouldBeEmpty();
        return parsed.Rule.ShouldNotBeNull();
    }

    /// <summary>The committed rule file loads and its pattern compiles, exactly as the analyzer would see it.</summary>
    public static void ShouldCompile(this FakeGitHubActivity commit)
    {
        CompiledRuleSet rules = CompiledRuleSet.Create([new RuleFile(commit.Path!, commit.Text!)]);
        rules.Errors.ShouldBeEmpty();
        rules.Rules.ShouldHaveSingleItem().Pattern.ShouldNotBeNull();
    }
}
