using Sagaro.Rules.Cli.Git;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class ProcessRunnerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sagaro-process-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Given_a_running_tool_When_the_command_is_cancelled_Then_the_tool_and_its_children_stop()
    {
        CancellationToken testToken = TestContext.Current.CancellationToken;
        using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(testToken);
        FileInfo ticks = new(Path.Combine(_folder, "ticks"));

        // A git alias runs in git's own shell, so this is a tool with a child on every OS. It ends by itself after about 30 s.
        Task run = ProcessRunner.GitAsync(_folder, cancel.Token, "-c", "alias.tick=!i=0; while [ $i -lt 300 ]; do echo tick >> ticks; sleep 0.1; i=$((i+1)); done", "tick");
        while (!ticks.Exists)
        {
            run.IsCompleted.ShouldBeFalse();
            await Task.Delay(50, testToken);
            ticks.Refresh();
        }

        await cancel.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(run);

        ticks.Refresh();
        long atCancel = ticks.Length;
        await Task.Delay(TimeSpan.FromSeconds(1), testToken);
        ticks.Refresh();
        ticks.Length.ShouldBe(atCancel);
    }
}
