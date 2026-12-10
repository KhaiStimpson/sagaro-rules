using System.Xml.Linq;
using Sagaro.Rules.Cli.Store;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>The MSBuild link file sagaro-rules writes for a clone: every build of the clone reads it, so it must always be valid.</summary>
public sealed class LinkFileTests
{
    [Fact]
    public void Given_a_clone_whose_path_has_two_hyphens_and_an_apostrophe_When_writing_its_link_Then_the_link_is_valid_xml_with_the_key()
    {
        RepoIdentity repo = new(@"C:\Users\O'Brien\src\shop--feat-x", "github.com/contoso/shop--x", "https://github.com/contoso/shop--x", IsGitRepo: true);

        XDocument link = XDocument.Parse(UserStore.LinkProps(repo));

        link.Root!.Descendants("SagaroStoreRepoKey").Single().Value.ShouldBe("github.com/contoso/shop--x");
        link.Root.DescendantNodes().OfType<XComment>().ShouldAllBe(c => !c.Value.Contains("shop", StringComparison.Ordinal));
    }
}
