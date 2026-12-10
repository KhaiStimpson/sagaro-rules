using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Core.Tests.Store;

public sealed class RepoIndexTests
{
    [Fact]
    public void Given_clones_recorded_When_rendered_and_read_back_Then_keys_names_and_paths_survive()
    {
        RepoIndex index = RepoIndex.Parse(null);
        index.Record("github.com/o/shop", @"C:\src\shop\").ShouldBeTrue();
        index.Record("github.com/o/shop", "C:/src/shop").ShouldBeFalse();
        index.Record("github.com/o/shop", "D:/wt/shop-feature").ShouldBeTrue();
        index.Record("local/0123456789abcdef", "/home/me/scratch").ShouldBeTrue();

        RepoIndex read = RepoIndex.Parse(index.Render());

        read.Entries.Select(e => e.Key).ShouldBe(["github.com/o/shop", "local/0123456789abcdef"]);
        RepoIndex.Entry shop = read.Find("github.com/o/shop")!;
        shop.Name.ShouldBe("shop");
        shop.Paths.ShouldBe(["C:/src/shop", "D:/wt/shop-feature"]);
    }

    [Fact]
    public void Given_a_hand_edited_file_with_an_unsafe_key_When_read_Then_that_entry_is_ignored()
    {
        RepoIndex.Parse("../../etc:\n  name: x\n  paths: []\n").Entries.ShouldBeEmpty();
    }
}
