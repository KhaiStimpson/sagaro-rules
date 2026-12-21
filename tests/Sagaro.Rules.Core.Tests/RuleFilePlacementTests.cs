using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Tests;

/// <summary>Where the lightbulb writes a new rule, and under which id and name. The folder has to be a folder the package reads for that project.</summary>
public sealed class RuleFilePlacementTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sagaro-folder-" + Guid.NewGuid().ToString("N"));

    public RuleFilePlacementTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "repo", ".git"));
        Directory.CreateDirectory(Path.Combine(_root, "repo", "src", "App"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("repo/.sagaro/rules/ repo/src/Directory.Build.props", RuleLayer.Repo, "repo")]
    [InlineData("repo/.sagaro/ repo/src/App/.sagaro/rules/", RuleLayer.Repo, "repo")]
    [InlineData("repo/.sagaro/rules/", RuleLayer.Project, "repo/src/App")]
    [InlineData("repo/src/Directory.Build.props", RuleLayer.Repo, "repo/src")]
    [InlineData(".sagaro/rules/ Directory.Build.props", RuleLayer.Repo, "repo/src")]
    public void Given_a_repo_layout_When_a_rule_is_added_Then_it_goes_to_the_root_the_package_uses(string layout, RuleLayer layer, string expected)
    {
        foreach (string entry in layout.Split(' '))
        {
            string path = Path.Combine(_root, entry);
            if (entry.EndsWith('/'))
            {
                Directory.CreateDirectory(path);
            }
            else
            {
                File.WriteAllText(path, "<Project />");
            }
        }

        string folder = RuleFilePlacement.RulesFolder(Path.Combine(_root, "repo", "src", "App", "App.csproj"), Path.Combine(_root, "repo", "src", "App.sln"), layer);

        Path.GetFullPath(folder).ShouldBe(Path.GetFullPath(Path.Combine(_root, expected, ".sagaro", "rules")));
    }

    [Fact]
    public void Given_existing_rule_files_When_picking_an_id_Then_the_lowest_free_id_is_used()
    {
        string[] existing = [TestPaths.RepoRules + "SR0001-a.yaml", "SR0003-c.yaml", TestPaths.ProjectRules + "notes.md"];

        string id = RuleFilePlacement.NextFreeId(existing, RuleLayer.Repo);

        id.ShouldBe("SR0002");
    }

    [Fact]
    public void Given_a_title_When_naming_the_file_Then_it_is_the_id_and_a_slug()
    {
        string fileName = RuleFilePlacement.FileName("SR0001", "Use IsBlank() instead of string.IsNullOrWhiteSpace");

        fileName.ShouldBe("SR0001-use-isblank-instead-of-string-isnullorwh.yaml");
    }
}
