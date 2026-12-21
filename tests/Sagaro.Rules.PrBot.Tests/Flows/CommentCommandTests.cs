using Sagaro.Rules.PrBot.Flows;

namespace Sagaro.Rules.PrBot.Tests.Flows;

public sealed class CommentCommandTests
{
    [Theory]
    [InlineData("/rule error \"No DateTime.Now\"", CommentCommandKind.Ban, "error", "No DateTime.Now", null, null)]
    [InlineData("/rule replace\n```suggestion\n    x.IsBlank();\n```", CommentCommandKind.Replace, null, null, "    x.IsBlank();", null)]
    [InlineData("/rule replace \"Use IsBlank()\"\n```suggestion\nx.IsBlank();\n```", CommentCommandKind.Replace, null, "Use IsBlank()", "x.IsBlank();", null)]
    [InlineData("```suggestion\nx.IsBlank();\n```\n/rule info \"Prefer IsBlank\"", CommentCommandKind.Replace, "info", "Prefer IsBlank", "x.IsBlank();", null)]
    [InlineData("```suggestion\nx.IsBlank();\n```", CommentCommandKind.None, null, null, "x.IsBlank();", null)]
    [InlineData("/rule ban \"x\"", CommentCommandKind.Invalid, null, null, null, "'ban' is not a severity; use warn, error or info.")]
    [InlineData("/rules are good", CommentCommandKind.None, null, null, null, null)]
    [InlineData("````md\n```\n/rule replace\n```\n````", CommentCommandKind.None, null, null, null, null)] // quoted inside a longer fence
    public void Given_a_comment_When_parsed_Then_the_command_and_the_suggestion_are_read(
        string body, CommentCommandKind kind, string? severity, string? message, string? suggestion, string? error)
    {
        CommentCommand command = CommentCommand.Parse(body);

        command.ShouldBe(new CommentCommand(kind, severity, message, suggestion, error));
    }
}
