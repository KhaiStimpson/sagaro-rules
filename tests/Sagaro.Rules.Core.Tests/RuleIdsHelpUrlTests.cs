using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleIdsHelpUrlTests
{
    [Theory]
    [InlineData("SR0001")]
    [InlineData("SR0042")]
    [InlineData("SR4999")]
    [InlineData(" sr0007 ")]
    public void Given_a_pool_id_When_the_default_help_url_is_built_Then_it_is_the_shared_rule_page(string id)
    {
        string url = RuleIds.DefaultHelpUrl(id);

        url.ShouldBe(RuleIds.HelpUrlBase + "rule.md");
    }

    [Theory]
    [InlineData("SR9000", "SR9000.md")]
    [InlineData("SR9999", "SR9999.md")]
    [InlineData("sr9999", "SR9999.md")]
    public void Given_a_reserved_id_When_the_default_help_url_is_built_Then_it_is_that_id_s_own_page(string id, string page)
    {
        string url = RuleIds.DefaultHelpUrl(id);

        url.ShouldBe(RuleIds.HelpUrlBase + page);
    }

    [Fact]
    public void Given_an_id_outside_the_pool_When_the_default_help_url_is_built_Then_it_still_links_to_the_shared_rule_page()
    {
        string url = RuleIds.DefaultHelpUrl("SR5000");

        url.ShouldBe(RuleIds.HelpUrlBase + "rule.md");
    }

    [Theory]
    [InlineData("SR0001")]
    [InlineData("SR9000")]
    [InlineData("SR9999")]
    public void Given_a_default_help_url_When_it_is_resolved_in_the_repo_Then_the_page_exists(string id)
    {
        string page = RuleIds.DefaultHelpUrl(id).Substring(RuleIds.HelpUrlBase.Length);

        File.Exists(RepoFiles.PathOf("docs/diagnostics/" + page)).ShouldBeTrue($"docs/diagnostics/{page} is missing");
    }
}
