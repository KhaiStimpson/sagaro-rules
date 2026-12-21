using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Tests.Infrastructure;
using Sagaro.Rules.PrBot.Webhooks;

namespace Sagaro.Rules.PrBot.Tests.Flows;

/// <summary>
/// Flow 3: PR #41 merges with three <c>.Where(...).FirstOrDefault()</c> → <c>.FirstOrDefault(...)</c> suggestions by
/// <c>alice</c> (twice) and <c>bob</c>, plus a plain comment and a bot's suggestion that don't count.
/// </summary>
public sealed class MiningFlowTests
{
    private const string Event = "pull_request";

    [Fact]
    public async Task Given_a_fix_suggested_three_times_by_two_reviewers_When_the_pr_merges_Then_a_rule_pr_leads_with_the_count_and_links_each_suggestion_but_not_the_bot_one()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.MergedPullRequest));

        PullRequestInfo pull = bot.GitHub.OpenedPullRequests().ShouldHaveSingleItem();
        (pull.Title, pull.Base.Name).ShouldBe(("feat(rules): add SR0003 Use $lines$.FirstOrDefault($x$) instead of $lines$.Where($x$).FirstOrDefault", "main"));
        pull.Body.ShouldStartWith("**This fix was suggested 3 times by 2 reviewers**");
        pull.Body.ShouldContain("(https://github.com/contoso/orders/pull/41#discussion_r2001) by `alice`");
        pull.Body.ShouldContain("(https://github.com/contoso/orders/pull/41#discussion_r2002) by `bob`");
        pull.Body.ShouldContain("(https://github.com/contoso/orders/pull/41#discussion_r2003) by `alice`");
        pull.Body.ShouldNotContain("discussion_r2005");
    }

    [Fact]
    public async Task Given_a_mined_rule_When_the_pr_merges_Then_the_rule_has_the_first_suggestion_as_its_examples_and_compiles()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.MergedPullRequest));

        Rule rule = bot.GitHub.CommittedRule();
        (rule.Examples!.Bad, rule.Examples.Good).ShouldBe(("order.Lines.Where(l => l.IsGift).FirstOrDefault()", "order.Lines.FirstOrDefault(l => l.IsGift)"));
        bot.GitHub.Commits().ShouldHaveSingleItem().ShouldCompile();
    }

    [Theory]
    [InlineData("PrBot:MiningMinOccurrences", "4", "Collected 3 suggestions from #41; no fix has been suggested 4 times by 2 reviewers yet.")]
    [InlineData("PrBot:MiningMinReviewers", "3", "Collected 3 suggestions from #41; no fix has been suggested 3 times by 3 reviewers yet.")]
    public async Task Given_one_short_of_a_threshold_When_the_pr_merges_Then_no_pr_is_opened(string setting, string value, string expected)
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub(), new Dictionary<string, string?> { [setting] = value });

        ProcessedDelivery? outcome = await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.MergedPullRequest));

        bot.GitHub.OpenedPullRequests().ShouldBeEmpty();
        outcome.ShouldNotBeNull().Outcome.ShouldBe(expected);
    }

    [Fact]
    public async Task Given_a_cluster_already_proposed_When_the_same_merge_is_delivered_again_Then_no_second_pr_is_opened()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());
        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.MergedPullRequest));

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.MergedPullRequest));

        bot.GitHub.OpenedPullRequests().Count.ShouldBe(1);
    }

    [Fact]
    public async Task Given_a_pr_closed_without_merging_When_delivered_Then_nothing_is_mined()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.MergedPullRequest).With("pull_request.merged", false).ToString());

        bot.GitHub.Activity.ShouldBeEmpty();
    }
}
