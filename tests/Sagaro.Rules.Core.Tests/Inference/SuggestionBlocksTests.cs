using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class SuggestionBlocksTests
{
    [Fact]
    public void Given_a_review_comment_with_a_suggestion_When_extracted_Then_the_block_body_is_returned()
    {
        const string Body = """
            We have `IsBlank()` for this.
            ```suggestion
                    if (customer.Name.IsBlank()) return false;
            ```
            """;

        IReadOnlyList<string> blocks = SuggestionBlocks.Extract(Body);

        blocks.ShouldBe(["        if (customer.Name.IsBlank()) return false;"]);
    }

    [Fact]
    public void Given_a_comment_with_two_suggestions_and_crlf_line_endings_When_extracted_Then_both_bodies_are_returned()
    {
        const string Body = "First:\r\n```suggestion\r\na();\r\n```\r\nSecond:\r\n```suggestion\r\nb();\r\nc();\r\n```";

        IReadOnlyList<string> blocks = SuggestionBlocks.Extract(Body);

        blocks.ShouldBe(["a();", "b();\nc();"]);
    }

    [Fact]
    public void Given_an_empty_suggestion_When_extracted_Then_it_is_an_empty_body()
    {
        IReadOnlyList<string> blocks = SuggestionBlocks.Extract("Delete this:\n```suggestion\n```\n");

        blocks.ShouldBe([""]);
    }

    [Fact]
    public void Given_a_plain_code_block_When_extracted_Then_it_is_not_a_suggestion()
    {
        IReadOnlyList<string> blocks = SuggestionBlocks.Extract("Like this:\n```csharp\nx.Any()\n```");

        blocks.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_longer_fence_containing_backticks_When_extracted_Then_the_inner_fence_is_part_of_the_body()
    {
        IReadOnlyList<string> blocks = SuggestionBlocks.Extract("````suggestion\n/// ```\n/// code\n````");

        blocks.ShouldBe(["/// ```\n/// code"]);
    }
}
