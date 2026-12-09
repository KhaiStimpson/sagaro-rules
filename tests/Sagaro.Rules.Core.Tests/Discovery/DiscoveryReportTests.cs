using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class DiscoveryReportTests
{
    private static Suggestion EmptyStringSuggestion()
    {
        RuleDraft draft = new() { Title = "Use string.Empty instead of \"\"", Match = "\"\"", Replace = "string.Empty" };
        SuggestionEvidence evidence = new(
            count: 2,
            total: 16,
            summary: "88% of 16 uses are string.Empty",
            locations: [new SuggestionLocation(@"C:\repo\src\Api\OrdersController.cs", 12, 24, "return \"\";")]);
        return new Suggestion("inconsistency-0123456789abcdef", SuggestionKind.Inconsistency, draft.Title, "88% of 16 uses are string.Empty; 2 use \"\".", evidence, draft, []);
    }

    [Fact]
    public void Given_a_suggestion_When_rendered_as_text_Then_the_answer_comes_first_and_the_evidence_follows()
    {
        Suggestion suggestion = EmptyStringSuggestion();

        string text = DiscoveryReport.ToText([suggestion], @"C:\repo\");

        text.ShouldBe("""
            Sagaro Rules found 1 suggestion.

            1. Use string.Empty instead of ""  (inconsistency)
               88% of 16 uses are string.Empty; 2 use "".
               id: inconsistency-0123456789abcdef
               evidence: 88% of 16 uses are string.Empty
                 src/Api/OrdersController.cs:12:24  return "";

            """.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void Given_a_suggestion_When_rendered_as_markdown_Then_it_has_a_heading_the_evidence_and_the_rule_to_accept()
    {
        Suggestion suggestion = EmptyStringSuggestion();

        string markdown = DiscoveryReport.ToMarkdown([suggestion], @"C:\repo\");

        markdown.ShouldContain("### 1. Use string.Empty instead of \"\"");
        markdown.ShouldContain("- `src/Api/OrdersController.cs:12:24` `return \"\";`");
        markdown.ShouldContain("```yaml\n");
        markdown.ShouldContain("match: \"\\\"\\\"\"");
    }

    [Fact]
    public void Given_a_nullability_suggestion_When_rendered_as_markdown_Then_it_shows_the_attribute_to_copy()
    {
        NullabilityGap gap = new("IsBlank", "value", "NotNullWhen", "[NotNullWhen(false)]");
        Suggestion suggestion = new("wrapper-nullability-1", SuggestionKind.WrapperNullability, "IsBlank() drops ...", "...", new SuggestionEvidence(1, 1, "1 attribute missing", []), null, [gap]);

        string markdown = DiscoveryReport.ToMarkdown([suggestion]);

        markdown.ShouldContain("Fix: add `[NotNullWhen(false)]` to IsBlank's value parameter");
    }

    [Fact]
    public void Given_no_suggestions_When_rendered_as_text_Then_it_says_so()
    {
        string text = DiscoveryReport.ToText([]);

        text.ShouldBe("Sagaro Rules found no new rules to suggest.\n");
    }
}
