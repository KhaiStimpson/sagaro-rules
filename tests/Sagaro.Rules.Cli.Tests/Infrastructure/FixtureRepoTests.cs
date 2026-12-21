using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Workspace;

namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>Fixture copies reuse one restore: each must load as if it had been restored where it is.</summary>
[Trait("Category", "Integration")]
public sealed class FixtureRepoTests
{
    [Fact]
    public async Task Given_two_copies_of_one_restored_fixture_When_loaded_Then_each_compiles_from_its_own_folder_without_diagnostics()
    {
        await using FixtureRepo first = await FixtureRepo.CreateAsync("Shop");
        await using FixtureRepo second = await FixtureRepo.CreateAsync("Shop");

        await ShouldLoadCleanlyAsync(first);
        await ShouldLoadCleanlyAsync(second);
    }

    private static async Task ShouldLoadCleanlyAsync(FixtureRepo repo)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        WorkspaceLoadResult result = await WorkspaceLoader.LoadAsync(input: null, repo.Root, progress: null, cancellationToken);
        using LoadedWorkspace workspace = result.Workspace.ShouldNotBeNull(result.Error);

        workspace.Diagnostics.ShouldBeEmpty();
        workspace.ProjectsNotLoaded.ShouldBeEmpty();
        workspace.Projects.Count.ShouldBe(2);
        foreach (Project project in workspace.Projects)
        {
            Compilation compilation = (await project.GetCompilationAsync(cancellationToken)).ShouldNotBeNull();
            compilation.GetDiagnostics(cancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
            project.Documents.ShouldAllBe(d => d.FilePath!.StartsWith(repo.Root, StringComparison.OrdinalIgnoreCase));
        }
    }
}
