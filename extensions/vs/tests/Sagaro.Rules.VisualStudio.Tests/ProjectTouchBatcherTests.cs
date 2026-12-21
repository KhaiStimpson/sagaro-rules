using Sagaro.Rules.VisualStudio.Host.Projects;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class ProjectTouchBatcherTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);

    private readonly FakeFileSystem _files = new(@"C:\repo\A\A.csproj", @"C:\repo\B\B.csproj", @"C:\repo\C\C.vbproj");
    private readonly TaskCompletionSource<bool> _window = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private ProjectTouchBatcher NewBatcher(List<string>? log = null) =>
        new(_files, _ => _window.Task, () => Now, log is null ? null : log.Add);

    [Fact]
    public async Task Given_requests_inside_one_window_Then_each_project_is_touched_once()
    {
        ProjectTouchBatcher batcher = NewBatcher();

        Task<IReadOnlyList<string>> first = batcher.TouchAsync([@"C:\repo\A\A.csproj", @"C:\repo\B\B.csproj"]);
        Task<IReadOnlyList<string>> second = batcher.TouchAsync([@"c:\REPO\a\a.csproj", @"C:\repo\C\C.vbproj"]);
        _files.Touched.ShouldBeEmpty();
        _window.SetResult(true);

        IReadOnlyList<string> touched = await first;
        (await second).ShouldBeSameAs(touched);
        touched.ShouldBe([@"C:\repo\A\A.csproj", @"C:\repo\B\B.csproj", @"C:\repo\C\C.vbproj"]);
        _files.Touched.Count.ShouldBe(3);
        _files.Touched.ShouldAllBe(t => t.Time == Now);
    }

    [Fact]
    public async Task Given_missing_files_and_non_project_paths_Then_they_are_skipped()
    {
        List<string> log = [];
        ProjectTouchBatcher batcher = NewBatcher(log);

        Task<IReadOnlyList<string>> task = batcher.TouchAsync([@"C:\repo\Gone\Gone.csproj", @"C:\repo\Directory.Build.props", "", @"C:\repo\A\A.csproj"]);
        _window.SetResult(true);

        (await task).ShouldBe([@"C:\repo\A\A.csproj"]);
        log.ShouldContain(l => l.Contains("Gone.csproj"));
    }

    [Fact]
    public async Task Given_a_flushed_batch_Then_the_next_request_starts_a_new_one()
    {
        int windows = 0;
        ProjectTouchBatcher batcher = new(_files, _ =>
        {
            windows++;
            return Task.CompletedTask;
        }, () => Now);

        await batcher.TouchAsync([@"C:\repo\A\A.csproj"]);
        await batcher.TouchAsync([@"C:\repo\A\A.csproj"]);

        windows.ShouldBe(2);
        _files.Touched.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Given_a_file_that_cannot_be_touched_Then_the_rest_still_are()
    {
        _files.Locked.Add(@"C:\repo\A\A.csproj");
        ProjectTouchBatcher batcher = NewBatcher();

        Task<IReadOnlyList<string>> task = batcher.TouchAsync([@"C:\repo\A\A.csproj", @"C:\repo\B\B.csproj"]);
        _window.SetResult(true);

        (await task).ShouldBe([@"C:\repo\B\B.csproj"]);
    }

    [Theory]
    [InlineData(@"C:\a\A.csproj", true)]
    [InlineData(@"C:\a\A.CSPROJ", true)]
    [InlineData(@"C:\a\A.fsproj", true)]
    [InlineData(@"C:\a\Directory.Build.props", false)]
    [InlineData(null, false)]
    public void Given_a_path_When_checked_Then_only_project_files_count(string? path, bool expected) => ProjectTouchBatcher.IsProjectFile(path).ShouldBe(expected);

    private sealed class FakeFileSystem(params string[] existing) : IProjectFileSystem
    {
        public List<(string Path, DateTime Time)> Touched { get; } = [];

        public HashSet<string> Locked { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool FileExists(string path) => existing.Contains(path, StringComparer.OrdinalIgnoreCase);

        public void SetLastWriteTimeUtc(string path, DateTime time)
        {
            if (Locked.Contains(path))
            {
                throw new IOException("The file is in use.");
            }

            Touched.Add((path, time));
        }
    }
}
