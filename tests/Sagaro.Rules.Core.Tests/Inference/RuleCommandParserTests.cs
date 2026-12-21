using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class RuleCommandParserTests
{
    [Theory]
    [InlineData("/rule warn \"Use IClock instead\"", "warning", "Use IClock instead")]
    [InlineData("/rule warning \"Use IClock instead\"", "warning", "Use IClock instead")]
    [InlineData("/rule error \"Use IClock instead\"", "error", "Use IClock instead")]
    [InlineData("/rule INFO \"Use IClock instead\"", "info", "Use IClock instead")]
    [InlineData("Good catch.\n\n   /rule    error   “Never new up HttpClient”  \n", "error", "Never new up HttpClient")]
    [InlineData("/rule info \"Prefer \\\"Any()\\\"\"", "info", "Prefer \"Any()\"")]
    public void Given_a_rule_command_When_parsed_Then_the_severity_and_message_are_read(string comment, string severity, string message)
    {
        RuleCommandParseResult result = RuleCommandParser.Parse(comment);

        result.Error.ShouldBeNull();
        RuleCommand command = result.Command.ShouldNotBeNull();
        command.Severity.ShouldBe(severity);
        command.Message.ShouldBe(message);
    }

    [Theory]
    [InlineData("/rule loud \"x\"", "'loud' is not a severity; use warn, error or info.")]
    [InlineData("/rule warn", "Add the message in quotes: /rule warn \"message\".")]
    [InlineData("/rule warn \"Use IClock", "The message has no closing quote.")]
    public void Given_a_broken_rule_command_When_parsed_Then_the_error_says_what_is_wrong(string comment, string error)
    {
        RuleCommandParseResult result = RuleCommandParser.Parse(comment);

        result.IsCommand.ShouldBeTrue();
        result.Command.ShouldBeNull();
        result.Error.ShouldBe(error);
    }

    [Theory]
    [InlineData("Looks good, but see /rules in the wiki.")]
    [InlineData("```suggestion\n/rule warn \"x\"\n```")]
    public void Given_a_comment_without_a_command_of_its_own_When_parsed_Then_it_is_not_a_command(string comment)
    {
        RuleCommandParseResult result = RuleCommandParser.Parse(comment);

        result.IsCommand.ShouldBeFalse();
        result.Error.ShouldBeNull();
    }
}
