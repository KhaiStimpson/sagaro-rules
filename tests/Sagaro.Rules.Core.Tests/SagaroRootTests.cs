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
