namespace Sagaro.Rules.Cli.Tests;

public sealed class CliColorTests
{
    [Theory]
    [InlineData(true, ConsoleColor.Red, "\u001b[31mtext\u001b[0m")]
    [InlineData(true, ConsoleColor.Yellow, "\u001b[33mtext\u001b[0m")]
    [InlineData(true, ConsoleColor.Gray, "\u001b[90mtext\u001b[0m")]
    [InlineData(true, ConsoleColor.Green, "\u001b[0mtext\u001b[0m")]
    [InlineData(false, ConsoleColor.Red, "text")]
    public void Given_a_terminal_with_or_without_colour_When_painting_Then_only_action_and_quiet_states_are_coloured(bool useColor, ConsoleColor color, string expected)
    {
        CliEnvironment env = new(TextWriter.Null, TextWriter.Null, Directory.GetCurrentDirectory(), useColor);

        env.Paint("text", color).ShouldBe(expected);
    }
}
