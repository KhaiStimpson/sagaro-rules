namespace Sagaro.Rules.PrBot.Tests.Replay;

/// <summary>How <c>tools/prbot-replay</c> finds the payload it is asked to replay; nothing else tests that tool.</summary>
public sealed class PayloadFilesTests
{
    [Fact]
    public void Given_an_existing_payload_When_found_Then_a_bare_name_an_absolute_path_and_a_relative_path_all_resolve_to_it()
    {
        string file = Path.Combine(PayloadFiles.Folder, PayloadFiles.Ping);

        PayloadFiles.Find(PayloadFiles.Ping).ShouldBe(file);
        PayloadFiles.Find(file).ShouldBe(file);
        PayloadFiles.Find(Path.Combine("Payloads", PayloadFiles.Ping), AppContext.BaseDirectory).ShouldBe(file);
    }

    [Theory]
    [InlineData("no-such.json")]
    [InlineData("missing/folder/no-such.json")]
    public void Given_a_payload_that_does_not_exist_When_found_Then_there_is_none_and_the_message_lists_the_available_ones(string nameOrPath)
    {
        PayloadFiles.Find(nameOrPath).ShouldBeNull();
        PayloadFiles.NotFoundMessage(nameOrPath).ShouldBe(
            $"No payload named {nameOrPath}. Available: installation.created.json, ping.json, pull_request.closed-merged.json, " +
            "pull_request_review_comment.rule-command.json, pull_request_review_comment.suggestion-rule.json");
    }
}
