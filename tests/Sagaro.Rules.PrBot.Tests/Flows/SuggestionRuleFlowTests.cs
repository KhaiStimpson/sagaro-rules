using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.PrBot.Tests.Infrastructure;

namespace Sagaro.Rules.PrBot.Tests.Flows;

/// <summary>
/// Flow 2: a suggestion block with <c>/rule replace</c> on
/// <c>if (string.IsNullOrWhiteSpace(customer.Name))</c> → <c>if (customer.Name.IsBlank())</c>.
/// </summary>
public sealed class SuggestionRuleFlowTests
{
    private const string Event = "pull_request_review_comment";

    [Fact]
    public async Task Given_a_suggestion_with_rule_replace_When_delivered_Then_the_rule_replaces_the_old_call_with_the_suggested_one()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.SuggestionRule));

        Rule rule = bot.GitHub.CommittedRule();
        (rule.Match, rule.Replace).ShouldBe(("string.IsNullOrWhiteSpace($value$)", "$value$.IsBlank()"));
    }

    [Fact]
    public async Task Given_a_suggestion_with_rule_replace_When_delivered_Then_the_rule_examples_are_the_before_and_after_code()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.SuggestionRule));

        RuleExamples examples = bot.GitHub.CommittedRule().Examples.ShouldNotBeNull();
        (examples.Bad, examples.Good).ShouldBe(("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()"));
    }

    [Fact]
    public async Task Given_a_suggestion_with_rule_replace_When_delivered_Then_the_rule_file_compiles()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.SuggestionRule));

        bot.GitHub.Commits().ShouldHaveSingleItem().ShouldCompile();
    }

    [Fact]
    public async Task Given_a_suggestion_with_rule_replace_When_delivered_Then_the_rule_file_starts_with_the_schema_modeline_once_then_who_created_it()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.SuggestionRule));

        string[] lines = bot.GitHub.Commits().ShouldHaveSingleItem().Text!.Split('\n');
        lines[0].ShouldBe(RuleFileWriter.SchemaModeline);
        lines[1].ShouldStartWith("# Created by Sagaro Rules");
        lines.Count(l => l.Contains("yaml-language-server", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task Given_a_suggestion_with_rule_replace_When_delivered_Then_the_pr_body_says_what_it_replaces_first()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.SuggestionRule));

        string body = bot.GitHub.OpenedPullRequests().ShouldHaveSingleItem().Body;
        body.ShouldStartWith("**SR0003 replaces `string.IsNullOrWhiteSpace($value$)` with `$value$.IsBlank()`** (warning, with a code fix).");
        body.ShouldEndWith("Created by Sagaro Rules from a review comment by `bob`.\n");
    }

    [Fact]
    public async Task Given_a_suggestion_with_rule_replace_When_delivered_Then_the_reply_links_the_pr()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, PayloadFiles.Read(PayloadFiles.SuggestionRule));

        bot.GitHub.Replies().ShouldHaveSingleItem().ShouldBe(
            "Opened #43: **SR0003** replaces `string.IsNullOrWhiteSpace($value$)` with `$value$.IsBlank()`, with a code fix.");
    }

    [Fact]
    public async Task Given_a_suggestion_with_a_severity_command_When_delivered_Then_the_replace_rule_takes_that_severity_and_message()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.SuggestionRule)
            .With("comment.body", "```suggestion\n        if (customer.Name.IsBlank())\n```\n/rule error \"Use IsBlank()\"")
            .ToString());

        Rule rule = bot.GitHub.CommittedRule();
        (rule.Severity, rule.Message, rule.Replace).ShouldBe(("error", "Use IsBlank()", "$value$.IsBlank()"));
    }

    [Fact]
    public async Task Given_a_plain_suggestion_without_rule_When_delivered_Then_the_bot_does_nothing()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.SuggestionRule)
            .With("comment.body", "```suggestion\n        if (customer.Name.IsBlank())\n```")
            .ToString());

        bot.GitHub.Activity.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_rule_replace_without_a_suggestion_block_When_delivered_Then_the_bot_asks_for_one()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.SuggestionRule).With("comment.body", "/rule replace").ToString());

        bot.GitHub.Replies().ShouldHaveSingleItem().ShouldStartWith("`/rule replace` needs a suggestion block");
    }

    [Fact]
    public async Task Given_a_suggestion_that_changes_nothing_When_delivered_Then_the_bot_explains_why_there_is_no_rule()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.SuggestionRule)
            .With("comment.body", "```suggestion\n        if (string.IsNullOrWhiteSpace(customer.Name))\n```\n/rule replace")
            .ToString());

        bot.GitHub.Replies().ShouldHaveSingleItem().ShouldBe("I couldn't make a rule from this suggestion: The suggestion doesn't change the code.");
    }
}
