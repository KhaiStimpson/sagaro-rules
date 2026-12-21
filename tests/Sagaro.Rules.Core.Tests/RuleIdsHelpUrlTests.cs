using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleIdsHelpUrlTests
{
    [Theory]
    [InlineData("SR0001", "rule.md")]
    [InlineData("SR0042", "rule.md")]
    [InlineData("SR4999", "rule.md")]
    [InlineData(" sr0007 ", "rule.md")]
    [InlineData("SR5000", "rule.md")]
    [InlineData("SR9000", "SR9000.md")]
    [InlineData("SR9999", "SR9999.md")]
    [InlineData("sr9999", "SR9999.md")]
    public void Given_an_id_When_the_default_help_url_is_built_Then_only_reserved_ids_have_their_own_page(string id, string page)
    {
        RuleIds.DefaultHelpUrl(id).ShouldBe(RuleIds.HelpUrlBase + page);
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
