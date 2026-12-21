using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class SuggestionBlocksTests
{
    public static TheoryData<string, string, string[]> Comments() => new()
    {
        {
            "one suggestion",
            """
            We have `IsBlank()` for this.
            ```suggestion
                    if (customer.Name.IsBlank()) return false;
            ```
            """,
            ["        if (customer.Name.IsBlank()) return false;"]
        },
        { "two suggestions, CRLF", "First:\r\n```suggestion\r\na();\r\n```\r\nSecond:\r\n```suggestion\r\nb();\r\nc();\r\n```", ["a();", "b();\nc();"] },
        { "empty suggestion", "Delete this:\n```suggestion\n```\n", [""] },
        { "plain code block", "Like this:\n```csharp\nx.Any()\n```", [] },
        { "longer fence around backticks", "````suggestion\n/// ```\n/// code\n````", ["/// ```\n/// code"] },
    };

    [Theory]
    [MemberData(nameof(Comments))]
    public void Given_a_review_comment_When_extracted_Then_only_suggestion_bodies_are_returned(string what, string comment, string[] bodies)
    {
        SuggestionBlocks.Extract(comment).ShouldBe(bodies, what);
    }
}
