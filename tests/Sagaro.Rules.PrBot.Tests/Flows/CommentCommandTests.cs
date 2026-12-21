using Sagaro.Rules.PrBot.Flows;

namespace Sagaro.Rules.PrBot.Tests.Flows;

public sealed class CommentCommandTests
{
    [Fact]
    public void Given_a_severity_command_without_a_suggestion_When_parsed_Then_it_is_a_ban()
    {
        CommentCommand command = CommentCommand.Parse("/rule error \"No DateTime.Now\"");

        (command.Kind, command.Severity, command.Message).ShouldBe((CommentCommandKind.Ban, "error", "No DateTime.Now"));
    }

    [Fact]
    public void Given_rule_replace_with_a_suggestion_When_parsed_Then_it_is_a_replace_with_the_suggestion_body()
    {
        CommentCommand command = CommentCommand.Parse("/rule replace\n```suggestion\n    x.IsBlank();\n```");

        (command.Kind, command.Suggestion).ShouldBe((CommentCommandKind.Replace, "    x.IsBlank();"));
    }

    [Fact]
    public void Given_rule_replace_with_a_message_When_parsed_Then_the_message_is_kept()
    {
        CommentCommand command = CommentCommand.Parse("/rule replace \"Use IsBlank()\"\n```suggestion\nx.IsBlank();\n```");

        command.Message.ShouldBe("Use IsBlank()");
    }

    [Fact]
    public void Given_a_severity_command_with_a_suggestion_When_parsed_Then_it_is_a_replace_with_that_severity()
    {
        CommentCommand command = CommentCommand.Parse("```suggestion\nx.IsBlank();\n```\n/rule info \"Prefer IsBlank\"");

        (command.Kind, command.Severity).ShouldBe((CommentCommandKind.Replace, "info"));
    }

    [Fact]
    public void Given_a_plain_suggestion_When_parsed_Then_there_is_no_command_but_the_suggestion_is_read()
    {
        CommentCommand command = CommentCommand.Parse("```suggestion\nx.IsBlank();\n```");

        (command.Kind, command.Suggestion).ShouldBe((CommentCommandKind.None, "x.IsBlank();"));
    }

    [Fact]
    public void Given_an_unknown_rule_word_When_parsed_Then_it_is_invalid_with_the_parser_message()
    {
        CommentCommand command = CommentCommand.Parse("/rule ban \"x\"");

        (command.Kind, command.Error).ShouldBe((CommentCommandKind.Invalid, "'ban' is not a severity; use warn, error or info."));
    }

    [Fact]
    public void Given_a_word_that_only_starts_with_rule_When_parsed_Then_there_is_no_command()
    {
        CommentCommand command = CommentCommand.Parse("/rules are good");

        command.Kind.ShouldBe(CommentCommandKind.None);
    }

    [Fact]
    public void Given_a_command_quoted_inside_a_longer_fence_When_parsed_Then_there_is_no_command()
    {
        CommentCommand command = CommentCommand.Parse("````md\n```\n/rule replace\n```\n````");

        command.Kind.ShouldBe(CommentCommandKind.None);
    }
}
