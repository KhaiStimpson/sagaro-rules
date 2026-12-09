using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Tests.Infrastructure;

namespace Sagaro.Rules.PrBot.Tests.Flows;

public sealed class IgnoredCommentTests
{
    private const string Event = "pull_request_review_comment";

    [Theory]
    [InlineData("dependabot[bot]", "Bot")]
    [InlineData("sagaro-rules[bot]", "Bot")]
    [InlineData("ci-helper", "Bot")]
    public async Task Given_a_rule_command_from_a_bot_When_delivered_Then_the_bot_does_nothing(string login, string type)
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("comment.user.login", login).With("comment.user.type", type).ToString());

        bot.GitHub.Activity.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("edited")]
    [InlineData("deleted")]
    public async Task Given_an_edited_or_deleted_comment_When_delivered_Then_the_bot_does_nothing(string action)
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("action", action).ToString());

        bot.GitHub.Activity.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_rule_command_on_a_non_csharp_file_When_delivered_Then_the_bot_does_nothing()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("comment.path", "docs/billing.md").With("comment.line", 3).ToString());

        bot.GitHub.Activity.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_comment_without_a_command_When_delivered_Then_the_bot_does_nothing()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("comment.body", "Should this be UTC?").ToString());

        bot.GitHub.Activity.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_command_inside_a_code_block_When_delivered_Then_the_bot_does_nothing()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("comment.body", "Try:\n```\n/rule warn \"x\"\n```").ToString());

        bot.GitHub.Activity.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_unknown_rule_command_When_delivered_Then_the_bot_replies_with_the_commands_it_understands()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("comment.body", "/rule please").ToString());

        bot.GitHub.Replies().ShouldHaveSingleItem().ShouldBe(
            "'please' is not a severity; use warn, error or info. I understand `/rule warn \"message\"`, `/rule error \"message\"`, "
            + "`/rule info \"message\"` and `/rule replace` with a suggestion block.");
    }

    [Fact]
    public async Task Given_an_unknown_rule_command_When_delivered_Then_no_pr_is_opened_and_the_comment_gets_a_confused_reaction()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("comment.body", "/rule").ToString());

        bot.GitHub.OpenedPullRequests().ShouldBeEmpty();
        bot.GitHub.Reactions().ShouldBe([ReactionContent.Eyes, ReactionContent.Confused]);
    }
}
