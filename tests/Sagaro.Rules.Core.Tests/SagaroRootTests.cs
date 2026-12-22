using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class SagaroRootTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sagaro-root-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Folder(string relative)
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void Given_a_sagaro_folder_above_When_finding_from_a_subfolder_Then_the_nearest_one_wins()
    {
        Folder("repo/.git");
        Folder("repo/.sagaro");
        Folder("repo/src/.sagaro");

        SagaroRoot.Find(Folder("repo/src/App")).ShouldBe(Path.Combine(_root, "repo", "src"));
    }

    [Fact]
    public void Given_a_sagaro_folder_above_the_git_folder_When_finding_Then_there_is_no_root()
    {
        Folder(".sagaro");
        Folder("repo/.git");

        SagaroRoot.Find(Folder("repo/src")).ShouldBeNull();
    }

    [Theory]
    [InlineData("only the store", "user/loose/App", null, null)]
    [InlineData("a folder that is the store's parent", "user", null, null)]
    [InlineData("a real root below the store", "user/loose/App", "user/loose", "user/loose")]
    [InlineData("a real root above the store", "user/loose/App", "", "")]
    public void Given_the_user_store_and_no_git_When_finding_Then_the_store_is_not_the_root(string scenario, string start, string? realRoot, string? expected)
    {
        string store = Folder("user/.sagaro");
        if (realRoot is not null)
        {
            Folder(Path.Combine(realRoot, ".sagaro"));
        }

        // The machine's temp folder is itself below the developer's home folder, and so below the real store.
        string[] stores = [store, .. SagaroRoot.StoreFolders()];
        string? root = expected is null ? null : Path.GetFullPath(Path.Combine(_root, expected)).TrimEnd(Path.DirectorySeparatorChar);

        SagaroRoot.Find(Folder(start), stores).ShouldBe(root, scenario);
        SagaroRoot.ForProject(Folder(start), stores).ShouldBe(root, scenario);
    }

    [Fact]
    public void Given_a_project_with_its_own_sagaro_folder_When_finding_its_root_Then_the_ancestor_wins()
    {
        Folder("repo/.git");
        Folder("repo/.sagaro");
        Folder("repo/src/App/.sagaro");

        SagaroRoot.ForProject(Path.Combine(_root, "repo", "src", "App")).ShouldBe(Path.Combine(_root, "repo"));
    }

    [Fact]
    public void Given_a_project_next_to_git_with_its_own_sagaro_When_finding_its_root_Then_it_is_its_own_root()
    {
        Folder("repo/.git");
        Folder("repo/.sagaro");
        Folder(".sagaro");

        SagaroRoot.ForProject(Path.Combine(_root, "repo")).ShouldBe(Path.Combine(_root, "repo"));
    }
}
