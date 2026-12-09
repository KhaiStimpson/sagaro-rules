using Sagaro.Rules.Cli.Tests.Infrastructure;
using Sagaro.Rules.Cli.Workspace;

namespace Sagaro.Rules.Cli.Tests;

public sealed class TargetResolverTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sagaro-target-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private void Touch(string name) => File.WriteAllText(Path.Combine(_folder, name), "");

    [Fact]
    public void Given_a_folder_with_one_solution_and_a_project_When_resolving_Then_the_solution_wins()
    {
        Touch("App.slnx");
        Touch("App.csproj");

        TargetResolver.Resolve(null, _folder).Path.ShouldBe(Path.Combine(_folder, "App.slnx"));
    }

    [Fact]
    public void Given_a_folder_with_two_solutions_When_resolving_Then_it_asks_which_one()
    {
        Touch("A.sln");
        Touch("B.slnx");

        TargetResolver.Resolve(null, _folder).Error!.ShouldContain("holds 2 solutions (A.sln, B.slnx). Say which one");
    }

    [Fact]
    public void Given_a_folder_with_only_a_project_When_resolving_Then_the_project_is_used()
    {
        Touch("App.csproj");

        TargetResolver.Resolve(".", _folder).Path.ShouldBe(Path.Combine(_folder, "App.csproj"));
    }

    [Fact]
    public async Task Given_two_solutions_When_running_a_command_Then_it_exits_with_a_usage_error()
    {
        Touch("A.sln");
        Touch("B.slnx");

        CliResult result = await SagaroCli.RunAsync(_folder, "test");

        result.ExitCode.ShouldBe(ExitCodes.UsageError);
        result.Error.ShouldContain("Say which one");
    }

    [Fact]
    public async Task Given_an_unknown_option_When_running_Then_it_exits_with_a_usage_error()
    {
        CliResult result = await SagaroCli.RunAsync(_folder, "test", "--nope");

        result.ExitCode.ShouldBe(ExitCodes.UsageError);
    }
}
