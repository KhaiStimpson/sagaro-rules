using System.Text.Json;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class TestCommandTests(SharedShop shop) : IClassFixture<SharedShop>
{
    [Fact]
    public async Task Given_rules_whose_examples_hold_When_testing_Then_every_rule_passes_and_it_exits_0()
    {
        CliResult result = await SagaroCli.RunAsync(shop.Repo.Root, "test");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("All 3 rules pass their examples.");
        result.Output.ShouldContain("PASS  SR0001  Use IsBlank() instead of string.IsNullOrWhiteSpace  (.sagaro/rules/SR0001-use-isblank.yaml)");
        result.Output.ShouldContain("PASS  SR0003  Don't new up HttpClient  (src/Shop.Web/.sagaro/rules/SR0003-no-new-httpclient.yaml)");
    }

    [Fact]
    public async Task Given_json_format_When_testing_Then_each_rule_has_a_status()
    {
        CliResult result = await SagaroCli.RunAsync(shop.Repo.Root, "test", "--format", "json");

        using JsonDocument json = JsonDocument.Parse(result.Output);
        json.RootElement.GetProperty("succeeded").GetBoolean().ShouldBeTrue();
        json.RootElement.GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("status").GetString()).ShouldBe(["passed", "passed", "passed"]);
    }

    [Fact]
    public async Task Given_a_bad_example_the_rule_doesnt_flag_When_testing_Then_the_reason_is_printed_and_it_exits_1()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        repo.Write(".sagaro/rules/SR0002-no-datetime-now.yaml", repo.Read(".sagaro/rules/SR0002-no-datetime-now.yaml").Replace("DateTime created = DateTime.Now;", "DateTime created = DateTime.Today;", StringComparison.Ordinal));

        CliResult result = await SagaroCli.RunAsync(repo.Root, "test");

        result.ExitCode.ShouldBe(ExitCodes.Failed, result.ToString());
        result.Output.ShouldStartWith("1 of 3 rules failed its examples.");
        result.Output.ShouldContain("FAIL  SR0002");
        result.Output.ShouldContain("The bad example should produce exactly one SR0002 finding, but it produced none.");
    }

    [Fact]
    public async Task Given_a_broken_rule_file_When_testing_Then_the_problem_is_listed_and_it_exits_1()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        repo.Write(".sagaro/rules/SR0009-broken.yaml", "id: SR0009\nmatch: \"\"\n");

        CliResult result = await SagaroCli.RunAsync(repo.Root, "test");

        result.ExitCode.ShouldBe(ExitCodes.Failed, result.ToString());
        result.Output.ShouldContain("1 rule file has problems:");
        result.Output.ShouldContain(".sagaro/rules/SR0009-broken.yaml(2): error: 'match' is empty.");
    }
}
