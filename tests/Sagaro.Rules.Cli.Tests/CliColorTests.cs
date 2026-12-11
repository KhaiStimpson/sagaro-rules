namespace Sagaro.Rules.Cli.Tests;

public sealed class CliColorTests
{
    [Fact]
    public void Given_a_colour_terminal_When_painting_Then_only_action_and_quiet_states_are_coloured()
    {
        CliEnvironment env = new(TextWriter.Null, TextWriter.Null, Directory.GetCurrentDirectory(), useColor: true);

        env.Paint("FAIL", ConsoleColor.Red).ShouldBe("\u001b[31mFAIL\u001b[0m");
        env.Paint("SHADOWED", ConsoleColor.Yellow).ShouldBe("\u001b[33mSHADOWED\u001b[0m");
        env.Paint("SKIP", ConsoleColor.Gray).ShouldBe("\u001b[90mSKIP\u001b[0m");
        env.Paint("PASS", ConsoleColor.Green).ShouldNotContain("[32m");
    }

    [Fact]
    public void Given_no_colour_When_painting_Then_the_text_is_unchanged()
    {
        CliEnvironment env = new(TextWriter.Null, TextWriter.Null, Directory.GetCurrentDirectory());

        env.Paint("FAIL", ConsoleColor.Red).ShouldBe("FAIL");
    }
}
