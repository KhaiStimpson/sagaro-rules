using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class DismissalFileTests
{
    [Fact]
    public void Given_dismissals_When_rendered_Then_entries_are_sorted_by_id_and_readable()
    {
        DismissedSuggestion second = new("layer-leak-00000000000000bb", "Keep Newtonsoft.Json out of Contoso.Api");
        DismissedSuggestion first = new("inconsistency-00000000000000aa", "Use string.Empty instead of \"\"") { DismissedBy = "khail", Reason = "both are fine here" };

        string yaml = DismissalFile.Render([second, first]);

        yaml.ShouldBe("""
            # Suggestions Sagaro Rules discovery won't show again (one entry per dismissed suggestion, sorted by id).
            - id: inconsistency-00000000000000aa
              title: "Use string.Empty instead of \"\""
              dismissedBy: "khail"
              reason: "both are fine here"
            - id: layer-leak-00000000000000bb
              title: "Keep Newtonsoft.Json out of Contoso.Api"

            """.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void Given_a_rendered_file_When_parsed_Then_every_field_round_trips()
    {
        DismissedSuggestion entry = new("unused-wrapper-0123456789abcdef", "Use \"IsBlank\"") { DismissedBy = "khail", Reason = "#not now: later" };

        IReadOnlyList<DismissedSuggestion> parsed = DismissalFile.Parse(DismissalFile.Render([entry]));

        DismissedSuggestion back = parsed.ShouldHaveSingleItem();
        back.Id.ShouldBe(entry.Id);
        back.Title.ShouldBe(entry.Title);
        back.DismissedBy.ShouldBe("khail");
        back.Reason.ShouldBe("#not now: later");
    }

    [Fact]
    public void Given_a_hand_edited_file_with_comments_and_unknown_keys_When_parsed_Then_the_entries_still_load()
    {
        const string Yaml = """
            # team decisions
            - id: a-1   # trailing comment
              title: First
              owner: someone
            - title: no id, skipped
            - id: 'b-2'
            """;

        IReadOnlyList<DismissedSuggestion> parsed = DismissalFile.Parse(Yaml);

        parsed.Select(d => d.Id).ShouldBe(["a-1", "b-2"]);
    }

    [Fact]
    public void Given_an_existing_file_When_a_suggestion_is_dismissed_Then_it_is_added_in_order_and_the_others_are_kept()
    {
        string existing = DismissalFile.Render([new DismissedSuggestion("c-3", "Third"), new DismissedSuggestion("a-1", "First")]);

        string updated = DismissalFile.Dismiss(existing, new DismissedSuggestion("b-2", "Second"));

        DismissalFile.Parse(updated).Select(d => d.Id).ShouldBe(["a-1", "b-2", "c-3"]);
    }

    [Fact]
    public void Given_an_already_dismissed_id_When_dismissed_again_Then_the_entry_is_replaced()
    {
        string existing = DismissalFile.Render([new DismissedSuggestion("a-1", "Old title")]);

        string updated = DismissalFile.Dismiss(existing, new DismissedSuggestion("a-1", "New title"));

        DismissalFile.Parse(updated).ShouldHaveSingleItem().Title.ShouldBe("New title");
    }

    [Theory]
    [InlineData(@"C:\repo\.sagaro\dismissed.yaml", true)]
    [InlineData("/repo/.sagaro/dismissed.yml", true)]
    [InlineData(@"C:\repo\.sagaro\rules\SR0001-a.yaml", false)]
    [InlineData(@"C:\repo\dismissed.yaml", false)]
    public void Given_a_path_When_checked_Then_only_sagaro_dismissed_yaml_is_a_dismissal_file(string path, bool expected)
    {
        bool actual = DismissalFile.IsDismissalFile(path);

        actual.ShouldBe(expected);
    }

    [Fact]
    public void Given_text_with_backslashes_and_quotes_When_other_suggestions_are_dismissed_Then_it_stays_the_same()
    {
        const string Reason = "C:\\logs\\ is \"fine\" # really\nsee the wiki";
        string text = DismissalFile.Render([new DismissedSuggestion("a-1", "First") { Reason = Reason }]);

        text = DismissalFile.Dismiss(text, new DismissedSuggestion("b-2", "Second"));
        text = DismissalFile.Dismiss(text, new DismissedSuggestion("c-3", "Third"));

        DismissalFile.Parse(text)[0].Reason.ShouldBe(Reason);
    }
}
