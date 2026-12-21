using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

public sealed class HelpTests
{
    [Fact]
    public async Task Given_the_hidden_bench_command_When_asking_for_help_Then_only_its_own_help_shows_it()
    {
        CliResult own = await SagaroCli.RunAsync(Path.GetTempPath(), "bench", "--help");
        CliResult root = await SagaroCli.RunAsync(Path.GetTempPath(), "--help");

        own.ExitCode.ShouldBe(ExitCodes.Ok);
        own.Output.ShouldContain("--iterations");
        root.Output.ShouldContain("discover");
        root.Output.ShouldNotContain("bench");
    }
}
