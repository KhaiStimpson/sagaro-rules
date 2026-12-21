using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class SuggestionPairExtractorTests
{
    private const string File = """
        using Contoso.Extensions;

        namespace Contoso.Orders;

        public sealed class CustomerValidator
        {
            public bool Validate(Customer customer, List<int> items)
            {
                if (string.IsNullOrWhiteSpace(customer.Name)) return false;
                if (items.Count() > 0) return true;
                if (customer == null)
                    throw new ArgumentNullException(nameof(customer));
                return false;
            }
        }
        """;

    [Theory]
    [InlineData("\n", 9, 9, "        if (customer.Name.IsBlank()) return false;\n", "string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()")]
    [InlineData("\n", 10, 10, "        if (items.Any()) return true;", "items.Count() > 0", "items.Any()")]
    [InlineData("\r\n", 10, 10, "        if (items.Any()) return true;\r\n", "items.Count() > 0", "items.Any()")]
    [InlineData("\n", 11, 12, "        ArgumentNullException.ThrowIfNull(customer);", "if (customer == null)\n            throw new ArgumentNullException(nameof(customer));", "ArgumentNullException.ThrowIfNull(customer);")]
    public void Given_a_suggestion_on_lines_of_a_file_When_extracted_Then_the_pair_is_the_smallest_whole_code_that_differs(
        string newLine, int startLine, int endLine, string suggestion, string before, string after)
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromFile(File.Replace("\n", newLine, StringComparison.Ordinal), startLine, endLine, suggestion);

        result.Status.ShouldBe(SuggestionPairStatus.Success);
        (result.Before, result.After).ShouldBe((before, after));
    }

    [Theory]
    [InlineData("if (string.IsNullOrWhiteSpace(order.Title))", "if (order.Title.IsBlank())", "string.IsNullOrWhiteSpace(order.Title)", "order.Title.IsBlank()")]
    [InlineData("await Task.Delay(100);", "await Task.Delay(200);", "Task.Delay(100)", "Task.Delay(200)")]
    [InlineData("Log(message);", "Log(message, level);", "Log(message)", "Log(message, level)")]
    public void Given_lines_without_the_file_When_extracted_Then_the_pair_is_still_trimmed(string beforeLines, string afterLines, string before, string after)
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromSnippets(beforeLines, afterLines);

        result.Status.ShouldBe(SuggestionPairStatus.Success);
        (result.Before, result.After).ShouldBe((before, after));
    }

    [Fact]
    public void Given_a_suggestion_identical_to_the_lines_When_extracted_Then_nothing_changed()
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromFile(File, 10, 10, "        if (items.Count() > 0) return true;");

        result.Status.ShouldBe(SuggestionPairStatus.NoChange);
    }

    [Fact]
    public void Given_a_line_range_outside_the_file_When_extracted_Then_the_result_is_an_error()
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromFile(File, 40, 41, "x");

        result.Status.ShouldBe(SuggestionPairStatus.Invalid);
        result.Error.ShouldBe("Lines 40-41 are not in the file, which has 15 lines.");
    }
}
