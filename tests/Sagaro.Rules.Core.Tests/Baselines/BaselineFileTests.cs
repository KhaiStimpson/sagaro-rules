using Sagaro.Rules.Core.Baselines;

namespace Sagaro.Rules.Core.Tests.Baselines;

public sealed class BaselineFileTests
{
    [Fact]
    public void Given_a_baseline_When_rendered_and_parsed_Then_the_entries_round_trip()
    {
        Baseline baseline = new("SR0001", [new BaselineEntry("src/B.cs", "bb", "x \"quoted\" \\ y"), new BaselineEntry("src/A.cs", "aa", "DateTime.Now")]);

        Baseline parsed = BaselineFile.Parse(BaselineFile.Render(baseline), "ignored").Baseline!;

        parsed.RuleId.ShouldBe("SR0001");
        parsed.Entries.Select(e => (e.File, e.Fingerprint, e.Snippet)).ShouldBe([("src/A.cs", "aa", "DateTime.Now"), ("src/B.cs", "bb", "x \"quoted\" \\ y")]);
    }

    [Fact]
    public void Given_an_empty_entries_list_without_a_rule_id_When_parsed_Then_the_file_name_gives_the_id()
    {
        BaselineParseResult result = BaselineFile.Parse("{\n  \"entries\": []\n}\n", "sr0100");

        result.Baseline!.RuleId.ShouldBe("SR0100");
        result.Baseline.Entries.ShouldBeEmpty();
    }

    [Fact]
    public void Given_text_that_is_not_json_When_parsed_Then_the_reason_is_returned()
    {
        BaselineParseResult result = BaselineFile.Parse("{ \"entries\": [ }", "SR0001");

        result.Baseline.ShouldBeNull();
        result.Error!.ShouldStartWith("The baseline isn't valid JSON");
    }

    [Fact]
    public void Given_an_entry_without_a_fingerprint_When_parsed_Then_the_reason_is_returned()
    {
        BaselineParseResult result = BaselineFile.Parse("{ \"entries\": [ { \"file\": \"a.cs\" } ] }", "SR0001");

        result.Error.ShouldBe("Each entry needs a \"file\" and a \"fingerprint\".");
    }

    [Theory]
    [InlineData(@"C:\repo\.sagaro\baseline\SR0001.json", true)]
    [InlineData("/repo/.sagaro/baseline/SR0001.json", true)]
    [InlineData("/repo/.sagaro/rules/SR0001.json", false)]
    [InlineData("/repo/.sagaro/baseline/nested/SR0001.json", false)]
    public void Given_a_path_When_checking_Then_only_json_files_directly_in_the_baseline_folder_are_baselines(string path, bool expected) =>
        BaselineFile.IsBaselineFile(path).ShouldBe(expected);

    [Fact]
    public void Given_a_baseline_path_When_finding_its_root_Then_it_is_the_folder_that_holds_sagaro() =>
        BaselineFile.RootOf(@"C:\repo\.sagaro\baseline\SR0001.json").ShouldBe("C:/repo");
}
