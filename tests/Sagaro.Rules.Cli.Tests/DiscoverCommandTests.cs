using System.Text.Json;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class DiscoverCommandTests(SharedShop shop) : IClassFixture<SharedShop>
{
    private static async Task<string> FirstSuggestionIdAsync(FixtureRepo repo)
    {
        CliResult json = await SagaroCli.RunAsync(repo.Root, "discover", "--format", "json");
        using JsonDocument document = JsonDocument.Parse(json.Output);
        return document.RootElement.GetProperty("suggestions")[0].GetProperty("id").GetString()!;
    }

    [Fact]
    public async Task Given_a_dominant_form_When_discovering_Then_the_inconsistency_is_suggested()
    {
        CliResult result = await SagaroCli.RunAsync(shop.Repo.Root, "discover");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldContain("string.Empty");
        result.Output.ShouldContain("sagaro-rules discover --accept <id>");
    }

    [Fact]
    public async Task Given_a_broken_rule_for_the_same_pattern_When_discovering_Then_the_inconsistency_is_still_suggested()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        repo.Write(".sagaro/rules/SR0004-use-string-empty.yaml", "id: SR0004\ntitle: Use string.Empty\nseverity: loud\nmatch: '\"\"'\nreplace: string.Empty\n");

        CliResult result = await SagaroCli.RunAsync(repo.Root, "discover");

        result.Output.ShouldContain("Use string.Empty", Case.Sensitive, result.ToString());
    }

    [Fact]
    public async Task Given_a_suggestion_When_dismissing_it_Then_it_is_written_and_no_longer_listed()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        string id = await FirstSuggestionIdAsync(repo);

        CliResult dismissed = await SagaroCli.RunAsync(repo.Root, "discover", "--dismiss", id, "--reason", "we like both");

        dismissed.ExitCode.ShouldBe(ExitCodes.Ok, dismissed.ToString());
        repo.Read(".sagaro/dismissed.yaml").ShouldContain("- id: " + id);
        repo.Read(".sagaro/dismissed.yaml").ShouldContain("reason: \"we like both\"");
        (await SagaroCli.RunAsync(repo.Root, "discover", "--format", "json")).Output.ShouldNotContain(id);
    }

    [Fact]
    public async Task Given_a_suggestion_When_accepting_it_Then_a_rule_file_with_the_next_free_id_is_written()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        string id = await FirstSuggestionIdAsync(repo);

        CliResult result = await SagaroCli.RunAsync(repo.Root, "discover", "--accept", id);

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("Created SR0004 in .sagaro/rules/SR0004-");
        Directory.GetFiles(repo.PathOf(".sagaro/rules"), "SR0004-*.yaml").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_an_unknown_id_When_dismissing_Then_it_is_a_usage_error()
    {
        CliResult result = await SagaroCli.RunAsync(shop.Repo.Root, "discover", "--dismiss", "inconsistency-0000000000000000");

        result.ExitCode.ShouldBe(ExitCodes.UsageError);
        result.Error.ShouldContain("There's no suggestion with id inconsistency-0000000000000000.");
    }
}
