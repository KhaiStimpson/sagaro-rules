using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleLayersTests
{
    [Fact]
    public void Given_every_layer_When_ordered_by_precedence_Then_it_runs_global_to_project()
    {
        RuleLayers.All.OrderBy(RuleLayers.Precedence).ShouldBe([RuleLayer.Global, RuleLayer.UserRepo, RuleLayer.UserProject, RuleLayer.Pack, RuleLayer.Repo, RuleLayer.Project]);
    }

    [Theory]
    [InlineData("global", RuleLayer.Global)]
    [InlineData("user-repo", RuleLayer.UserRepo)]
    [InlineData("userRepo", RuleLayer.UserRepo)]
    [InlineData("USER_PROJECT", RuleLayer.UserProject)]
    [InlineData("pack", RuleLayer.Pack)]
    [InlineData("repo", RuleLayer.Repo)]
    [InlineData("project", RuleLayer.Project)]
    public void Given_a_layer_name_When_parsed_Then_it_is_that_layer(string name, RuleLayer expected)
    {
        RuleLayers.TryParse(name, out RuleLayer layer).ShouldBeTrue();
        layer.ShouldBe(expected);
        RuleLayers.TryParse(RuleLayers.ToName(layer), out RuleLayer roundTrip).ShouldBeTrue();
        roundTrip.ShouldBe(expected);
    }

    [Fact]
    public void Given_an_unknown_name_When_parsed_Then_it_fails() => RuleLayers.TryParse("team", out _).ShouldBeFalse();

    [Theory]
    [InlineData(RuleLayer.Repo, "SR0003")]
    [InlineData(RuleLayer.Project, "SR0003")]
    [InlineData(RuleLayer.Global, "SR4001")]
    [InlineData(RuleLayer.UserRepo, "SR4001")]
    public void Given_used_ids_When_picking_the_next_id_for_a_layer_Then_it_comes_from_that_layers_range(RuleLayer layer, string expected)
    {
        RuleFilePlacement.NextFreeId(["SR0001-a.yaml", "SR0002", "SR4000-b.yaml"], layer).ShouldBe(expected);
    }

    [Fact]
    public void Given_ids_up_to_SR3999_When_picking_a_repo_id_Then_it_never_takes_a_store_id()
    {
        IEnumerable<string> used = Enumerable.Range(1, 3999).Select(RuleIds.Format);

        RuleFilePlacement.NextFreeId(used, RuleLayer.Repo).ShouldBe("SR3999");
    }

    [Theory]
    [InlineData(@"C:\Users\dev\.sagaro\global\rules\SR4001-x.yaml", "global/rules/SR4001-x.yaml")]
    [InlineData("/home/dev/.sagaro/repos/github.com/o/r/rules/SR4001-x.yaml", "repos/github.com/o/r/rules/SR4001-x.yaml")]
    [InlineData("/elsewhere/SR4001-x.yaml", "SR4001-x.yaml")]
    public void Given_a_store_file_When_displayed_Then_the_path_starts_at_the_store_folder(string path, string expected)
    {
        RulePaths.StoreDisplayPath(path).ShouldBe(expected);
    }
}
