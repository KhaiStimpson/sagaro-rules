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
    [InlineData("action", "edited")]
    [InlineData("action", "deleted")]
    [InlineData("comment.path", "docs/billing.md")]
    [InlineData("comment.body", "Should this be UTC?")]
    [InlineData("comment.body", "Try:\n```\n/rule warn \"x\"\n```")]
    public async Task Given_a_comment_that_is_not_a_new_command_on_csharp_When_delivered_Then_the_bot_does_nothing(string field, string value)
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With(field, value).ToString());

        bot.GitHub.Activity.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/rule please", "'please' is not a severity; use warn, error or info.")]
    [InlineData("/rule", "Say how severe the rule is: /rule warn|error|info \"message\".")]
    public async Task Given_an_unknown_rule_command_When_delivered_Then_the_bot_replies_with_the_commands_it_understands_and_opens_no_pr(string body, string problem)
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        await bot.ReplayAsync(Event, JsonPayload.From(PayloadFiles.RuleCommand).With("comment.body", body).ToString());

        bot.GitHub.Replies().ShouldHaveSingleItem().ShouldBe(
            problem + " I understand `/rule warn \"message\"`, `/rule error \"message\"`, `/rule info \"message\"` and `/rule replace` with a suggestion block.");
        bot.GitHub.OpenedPullRequests().ShouldBeEmpty();
        bot.GitHub.Reactions().ShouldBe([ReactionContent.Eyes, ReactionContent.Confused]);
    }
}
