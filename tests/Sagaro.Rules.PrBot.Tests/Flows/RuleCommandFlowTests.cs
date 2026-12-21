using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Tests.Infrastructure;

namespace Sagaro.Rules.PrBot.Tests.Flows;

/// <summary>Flow 1: <c>/rule warn "..."</c> on a line of PR #42 (<c>DateTime due = DateTime.Now.AddDays(30);</c>).</summary>
public sealed class RuleCommandFlowTests
{
    private const string Event = "pull_request_review_comment";
    private const string MainTip = "7d2b4f6a8c0e2a4c6e8a0c2e4a6c8e0a2c4e6a8c";

    [Fact]
    public async Task Given_a_rule_command_When_delivered_Then_a_rule_file_that_bans_the_static_member_is_committed_to_a_new_branch()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.RuleCommand));

        FakeGitHubActivity branch = bot.GitHub.ActivityOf(FakeGitHubActivityKind.BranchCreated).ShouldHaveSingleItem();
        (branch.Branch, branch.Sha).ShouldBe(("sagaro-rules/SR0003-use-iclock-instead-of-datetime-now-so-te", MainTip));
        FakeGitHubActivity commit = bot.GitHub.Commits().ShouldHaveSingleItem();
        commit.Path.ShouldBe(".sagaro/rules/SR0003-use-iclock-instead-of-datetime-now-so-te.yaml");
        commit.ShouldCompile();
        Rule rule = bot.GitHub.CommittedRule();
        (rule.Id, rule.Match, rule.Replace, rule.Severity, rule.Message).ShouldBe(
            ("SR0003", "System.DateTime.Now", (string?)null, "warning", "Use IClock instead of DateTime.Now, so tests can control time."));
    }

    [Fact]
    public async Task Given_a_rule_command_When_delivered_Then_the_pr_says_what_the_rule_flags_first_and_credits_the_reviewer_without_a_mention()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.RuleCommand));

        PullRequestInfo pull = bot.GitHub.OpenedPullRequests().ShouldHaveSingleItem();
        (pull.Number, pull.Title, pull.Base.Name).ShouldBe((43, "feat(rules): add SR0003 Use IClock instead of DateTime.Now, so tests can control time", "main"));
        pull.Body.ShouldStartWith("**SR0003 flags `System.DateTime.Now`** as a warning: \"Use IClock instead of DateTime.Now, so tests can control time.\"");
        pull.Body.ShouldContain("```csharp\nDateTime due = DateTime.Now.AddDays(30);\n```");
        pull.Body.ShouldContain("[a review comment](https://github.com/contoso/orders/pull/42#discussion_r1001)");
        pull.Body.ShouldEndWith("Created by Sagaro Rules from a review comment by `alice`.\n");
        pull.Body.ShouldNotContain("@alice");
    }

    [Fact]
    public async Task Given_a_rule_command_When_delivered_Then_the_bot_reacts_and_its_reply_links_the_pr_and_says_which_code_was_picked()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.RuleCommand));

        bot.GitHub.Replies().ShouldHaveSingleItem().ShouldBe(
            "Opened #43: **SR0003** flags `DateTime.Now` as a warning. I picked `DateTime.Now` because your message names `Now`; "
            + "also on that line: `DateTime.Now.AddDays(30)`.");
        bot.GitHub.Reactions().ShouldBe([ReactionContent.Eyes, ReactionContent.Rocket]);
    }

    [Fact]
    public async Task Given_a_message_that_names_no_member_When_delivered_Then_the_static_member_is_still_picked_over_the_instance_call()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("comment.body", "/rule error \"Inject the clock\"").ToString());

        bot.GitHub.CommittedRule().Match.ShouldBe("System.DateTime.Now");
    }

    [Fact]
    public async Task Given_an_existing_rule_with_the_same_pattern_When_delivered_Then_the_bot_replies_instead_of_opening_a_pr()
    {
        await using BotHost bot = await Bot.StartAsync(GitHubWithDateTimeNowRule(enabled: true));

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.RuleCommand));

        bot.GitHub.OpenedPullRequests().ShouldBeEmpty();
        bot.GitHub.Replies().ShouldHaveSingleItem().ShouldStartWith("**SR0007** already covers this (`.sagaro/rules/SR0007-no-datetime-now.yaml`");
    }

    [Fact]
    public async Task Given_a_rule_pr_is_already_open_When_another_rule_is_requested_Then_it_takes_the_next_id()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());
        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.RuleCommand));

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.SuggestionRule));

        bot.GitHub.OpenedPullRequests().Select(p => p.Title[..24]).ShouldBe(["feat(rules): add SR0003 ", "feat(rules): add SR0004 "]);
    }

    [Fact]
    public async Task Given_a_comment_on_a_blank_line_When_delivered_Then_the_bot_says_there_is_nothing_to_flag()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("comment.line", 13).ToString());

        bot.GitHub.Replies().ShouldHaveSingleItem().ShouldStartWith("I couldn't find a call, member access or `new` on line 13 to flag.");
    }

    [Fact]
    public async Task Given_code_whose_types_live_elsewhere_in_the_repo_When_delivered_Then_the_rule_matches_by_syntax_and_the_reply_says_so()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand)
            .With("comment.line", 15)
            .With("comment.body", "/rule info \"Create invoices with InvoiceFactory\"")
            .ToString());

        bot.GitHub.CommittedRule().Match.ShouldBe("new Invoice($arg1$, $arg2$, $arg3$)");
        bot.GitHub.Replies().ShouldHaveSingleItem().ShouldContain("the pattern matches by name only");
    }

    [Fact]
    public async Task Given_a_multi_line_comment_When_delivered_Then_code_from_every_commented_line_is_considered()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand)
            .With("comment.start_line", 9)
            .With("comment.line", 11)
            .With("comment.body", "/rule warn \"Use Guard.Against instead of throwing ArgumentException\"")
            .ToString());

        bot.GitHub.CommittedRule().Match.ShouldBe("new System.ArgumentException($message:string$, $paramName:string$)");
    }

    [Fact]
    public async Task Given_a_disabled_rule_with_the_same_pattern_When_delivered_Then_a_new_rule_is_still_proposed()
    {
        await using BotHost bot = await Bot.StartAsync(GitHubWithDateTimeNowRule(enabled: false));

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.RuleCommand));

        bot.GitHub.OpenedPullRequests().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_the_pull_request_cant_be_opened_When_delivered_Then_no_branch_is_left_claiming_the_id()
    {
        FakeGitHubApi github = PayloadFiles.SeededGitHub();
        github.RefusePullRequests = true;
        await using BotHost bot = await Bot.StartAsync(github);
        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.RuleCommand));

        github.RefusePullRequests = false;
        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.RuleCommand));

        bot.GitHub.OpenedPullRequests().ShouldHaveSingleItem().Title.ShouldStartWith("feat(rules): add SR0003 ");
    }

    private static FakeGitHubApi GitHubWithDateTimeNowRule(bool enabled)
    {
        FakeGitHubApi github = PayloadFiles.SeededGitHub();
        github.Commit("contoso", "orders", "main", new Dictionary<string, string>
        {
            [".sagaro/rules/SR0007-no-datetime-now.yaml"] =
                $"id: SR0007\ntitle: \"No DateTime.Now\"\nenabled: {(enabled ? "true" : "false")}\nmatch: \"System.DateTime.Now\"\n",
        });
        return github;
    }
}
