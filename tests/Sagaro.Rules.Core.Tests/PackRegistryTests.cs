using System.Text.Json.Nodes;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

/// <summary>packs/registry.yaml is what keeps two packs from using the same ids (docs/packs.md).</summary>
public sealed class PackRegistryTests
{
    private static readonly (string First, string Last, string Pack)[] Blocks =
        [.. YamlJson.ToJson(File.ReadAllText(RepoFiles.PathOf("packs/registry.yaml")))!["blocks"]!.AsArray()
            .Select(b => (Text(b!, "first"), Text(b!, "last"), Text(b!, "pack")))];

    [Fact]
    public void Given_the_registry_When_read_Then_every_block_is_a_whole_hundred_in_the_pack_range()
    {
        foreach ((string first, string last, string pack) in Blocks)
        {
            RuleIds.IsInPackPool(first).ShouldBeTrue(pack);
            first.ShouldEndWith("00");
            last.ShouldBe(first[..4] + "99", pack);
        }
    }

    [Fact]
    public void Given_the_registry_When_read_Then_no_block_is_reserved_twice_and_the_first_is_Sagaro_Rules_Essentials()
    {
        Blocks.Select(b => b.First).ShouldBeUnique();
        Blocks.Single(b => b.Pack == "Sagaro.Rules.Essentials").First.ShouldBe("SR5000");
    }

    [Fact]
    public void Given_the_packs_in_this_repo_When_reading_their_rules_Then_every_id_is_in_the_packs_own_block()
    {
        foreach (string file in Directory.GetFiles(RepoFiles.PathOf("packs"), "*.yaml", SearchOption.AllDirectories).Where(f => !f.EndsWith("registry.yaml", StringComparison.Ordinal)))
        {
            string pack = Path.GetRelativePath(RepoFiles.PathOf("packs"), file).Split(Path.DirectorySeparatorChar)[0];
            string id = Path.GetFileName(file)[..6];

            RuleIds.Format(RuleIds.PackBlockOf(id)).ShouldBe(Blocks.Single(b => b.Pack == pack).First, file);
        }
    }

    private static string Text(JsonNode block, string key) => block[key].ShouldNotBeNull($"a block has no '{key}'").GetValue<string>();
}
