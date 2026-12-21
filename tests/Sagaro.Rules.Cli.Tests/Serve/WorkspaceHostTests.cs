using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Cli.Serve;
using Sagaro.Rules.Cli.Workspace;

namespace Sagaro.Rules.Cli.Tests.Serve;

public sealed class WorkspaceHostTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sagaro-host-").FullName;
    private readonly WorkspaceHost _host = new();

    public WorkspaceHostTests()
    {
        File.WriteAllText(FileA, "class A { }");
        _host.SetLoaded(Workspace());
    }

    private string FileA => Path.Combine(_folder, "A.cs");

    public void Dispose()
    {
        _host.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Given_an_unsaved_buffer_When_the_file_changes_on_disk_Then_the_buffer_wins_until_it_is_closed()
    {
        _host.SetBuffer(FileA, "class Unsaved { }");
        File.WriteAllText(FileA, "class Saved { }");

        _host.ApplyDiskChanges([(FileA, "changed")]).ShouldBeNull();
        (await TextAsync(FileA)).ToString().ShouldBe("class Unsaved { }");

        _host.SetBuffer(FileA, null);
        (await TextAsync(FileA)).ToString().ShouldBe("class Saved { }");
    }

    [Fact]
    public void Given_files_created_and_deleted_on_disk_When_applied_Then_the_solution_follows()
    {
        string added = Path.Combine(_folder, "B.cs");
        File.WriteAllText(added, "class B { }");

        _host.ApplyDiskChanges([(added, "created"), (FileA, "deleted")]).ShouldNotBeNull();

        _host.Current.Solution.Projects.Single().Documents.Select(d => d.FilePath).ShouldBe([added]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Given_a_file_changed_on_disk_When_applied_Then_its_encoding_is_kept_for_the_fix_that_writes_it_back(bool bom)
    {
        File.WriteAllText(FileA, "class Changed { }", new UTF8Encoding(bom));

        _host.ApplyDiskChanges([(FileA, "changed")]);

        (await TextAsync(FileA)).Encoding.ShouldNotBeNull().GetPreamble().Length.ShouldBe(bom ? 3 : 0);
    }

    [Fact]
    public async Task Given_a_reload_When_it_finishes_Then_waiting_for_the_workspace_gives_the_new_one()
    {
        LoadedWorkspace reloaded = Workspace();

        _host.Replace(reloaded);

        await _host.Loaded;
        _host.Workspace.ShouldBeSameAs(reloaded);
    }

    private async Task<SourceText> TextAsync(string path)
    {
        Solution solution = _host.Current.Solution;
        return await solution.GetDocument(solution.GetDocumentIdsWithFilePath(path).Single())!.GetTextAsync(TestContext.Current.CancellationToken);
    }

    private LoadedWorkspace Workspace()
    {
        MSBuildWorkspace workspace = MSBuildWorkspace.Create();
        ProjectId id = ProjectId.CreateNewId();
        Solution solution = workspace.CurrentSolution
            .AddProject(ProjectInfo.Create(id, VersionStamp.Default, "App", "App", LanguageNames.CSharp, filePath: Path.Combine(_folder, "App.csproj")))
            .AddDocument(DocumentId.CreateNewId(id), "A.cs", SourceText.From("class A { }"), filePath: FileA);
        return new LoadedWorkspace(workspace, solution, _folder, _folder, [], [], [], TimeSpan.Zero);
    }
}
