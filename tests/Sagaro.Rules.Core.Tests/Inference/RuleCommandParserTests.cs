using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class RuleCommandParserTests
{
    [Theory]
    [InlineData("warn", "warning")]
    [InlineData("warning", "warning")]
    [InlineData("error", "error")]
    [InlineData("INFO", "info")]
    public void Given_a_rule_command_When_parsed_Then_the_severity_is_read(string word, string severity)
    {
        RuleCommandParseResult result = RuleCommandParser.Parse($"/rule {word} \"Use IClock instead\"");

        result.Command.ShouldNotBeNull().Severity.ShouldBe(severity);
    }

    [Fact]
    public void Given_a_rule_command_When_parsed_Then_the_message_is_read()
    {
        RuleCommandParseResult result = RuleCommandParser.Parse("/rule warn \"Use IClock instead\"");

        result.Command.ShouldNotBeNull().Message.ShouldBe("Use IClock instead");
    }

    [Fact]
    public void Given_extra_whitespace_and_curly_quotes_When_parsed_Then_the_command_is_read()
    {
        RuleCommandParseResult result = RuleCommandParser.Parse("Good catch.\n\n   /rule    error   “Never new up HttpClient”  \n");

        result.Error.ShouldBeNull();
        result.Command.ShouldNotBeNull().Message.ShouldBe("Never new up HttpClient");
    }

    [Fact]
    public void Given_an_escaped_quote_in_the_message_When_parsed_Then_it_is_kept()
    {
        RuleCommandParseResult result = RuleCommandParser.Parse("/rule info \"Prefer \\\"Any()\\\"\"");

        result.Command.ShouldNotBeNull().Message.ShouldBe("Prefer \"Any()\"");
    }

    [Fact]
    public void Given_an_unknown_severity_When_parsed_Then_the_result_is_a_parse_error()
    {
        RuleCommandParseResult result = RuleCommandParser.Parse("/rule loud \"x\"");

        result.IsCommand.ShouldBeTrue();
        result.Command.ShouldBeNull();
        result.Error.ShouldNotBeNull().ShouldContain("loud");
    }

    [Fact]
    public void Given_a_command_without_a_message_When_parsed_Then_the_result_is_a_parse_error()
    {
        RuleCommandParseResult result = RuleCommandParser.Parse("/rule warn");

        result.Error.ShouldNotBeNull();
    }

    [Fact]
    public void Given_an_unterminated_message_When_parsed_Then_the_result_is_a_parse_error()
    {
        RuleCommandParseResult result = RuleCommandParser.Parse("/rule warn \"Use IClock");

        result.Error.ShouldNotBeNull();
    }

    [Fact]
    public void Given_a_comment_without_a_command_When_parsed_Then_it_is_not_a_command()
    {
        RuleCommandParseResult result = RuleCommandParser.Parse("Looks good, but see /rules in the wiki.");

        result.IsCommand.ShouldBeFalse();
        result.Error.ShouldBeNull();
    }

    [Fact]
    public void Given_a_command_inside_a_suggestion_block_When_parsed_Then_it_is_ignored()
    {
        RuleCommandParseResult result = RuleCommandParser.Parse("```suggestion\n/rule warn \"x\"\n```");

        result.IsCommand.ShouldBeFalse();
    }
}
