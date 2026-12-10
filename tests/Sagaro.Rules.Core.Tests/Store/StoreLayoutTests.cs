using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Core.Tests.Store;

public sealed class StoreLayoutTests
{
    private static readonly string Home = Path.Combine(Path.GetTempPath(), "sagaro-home");
    private static readonly string Repo = Path.Combine(Path.GetTempPath(), "shop");

    [Fact]
    public void Given_a_key_When_asking_for_the_layers_folders_Then_they_follow_the_documented_layout()
    {
        StoreLayout layout = new(Home);

        Slash(layout.RulesFolder(RuleLayer.Global, null, null)).ShouldEndWith("sagaro-home/global/rules");
        Slash(layout.RulesFolder(RuleLayer.UserRepo, "github.com/o/shop", null)).ShouldEndWith("sagaro-home/repos/github.com/o/shop/rules");
        Slash(layout.RulesFolder(RuleLayer.UserProject, "github.com/o/shop", "src/Shop.Web")).ShouldEndWith("sagaro-home/repos/github.com/o/shop/projects/src/Shop.Web/rules");
        Slash(layout.BaselineFile("github.com/o/shop", "SR4001")).ShouldEndWith("repos/github.com/o/shop/baseline/SR4001.json");
        Slash(layout.DismissedFile("github.com/o/shop")).ShouldEndWith("repos/github.com/o/shop/dismissed.yaml");
    }

    [Fact]
    public void Given_a_repo_layer_When_asking_for_a_store_folder_Then_it_refuses() =>
        Should.Throw<ArgumentException>(() => new StoreLayout(Home).RulesFolder(RuleLayer.Repo, "k", null));

    [Fact]
    public void Given_projects_When_keyed_Then_the_folder_is_relative_to_the_root_and_the_root_itself_is_dot_root()
    {
        StoreLayout.ProjectFolderKey(Repo, Path.Combine(Repo, "src", "Shop.Web")).ShouldBe("src/Shop.Web");
        StoreLayout.ProjectFolderKey(Repo, Repo).ShouldBe(".root");
        StoreLayout.ProjectFolderKey(Repo, Path.Combine(Path.GetTempPath(), "elsewhere")).ShouldBeNull();
    }

    [Fact]
    public void Given_a_clone_path_When_named_for_msbuild_Then_separators_become_dashes_and_colons_go()
    {
        string name = StoreLayout.LinkName(Path.Combine(Repo, "sub") + Path.DirectorySeparatorChar);

        name.ShouldNotContain(":");
        name.ShouldNotContain("/");
        name.ShouldNotContain("\\");
        name.ShouldEndWith("-shop-sub");
    }

    private static string Slash(string path) => path.Replace('\\', '/');
}
