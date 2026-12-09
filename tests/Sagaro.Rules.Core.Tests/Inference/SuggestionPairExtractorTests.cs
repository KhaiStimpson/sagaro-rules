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

    [Fact]
    public void Given_a_suggestion_on_one_line_When_extracted_Then_the_pair_is_trimmed_to_the_differing_expression()
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromFile(File, 9, 9, "        if (customer.Name.IsBlank()) return false;\n");

        result.Status.ShouldBe(SuggestionPairStatus.Success);
        (result.Before, result.After).ShouldBe(("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()"));
    }

    [Fact]
    public void Given_a_suggestion_that_keeps_the_receiver_When_extracted_Then_the_whole_expression_is_kept()
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromFile(File, 10, 10, "        if (items.Any()) return true;");

        (result.Before, result.After).ShouldBe(("items.Count() > 0", "items.Any()"));
    }

    [Fact]
    public void Given_a_suggestion_over_two_lines_When_extracted_Then_the_pair_is_the_differing_statement()
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromFile(File, 11, 12, "        ArgumentNullException.ThrowIfNull(customer);");

        result.Before.ShouldBe("if (customer == null)\n            throw new ArgumentNullException(nameof(customer));");
        result.After.ShouldBe("ArgumentNullException.ThrowIfNull(customer);");
    }

    [Fact]
    public void Given_a_file_with_windows_line_endings_When_extracted_Then_lines_are_counted_the_same()
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromFile(File.Replace("\n", "\r\n", StringComparison.Ordinal), 10, 10, "        if (items.Any()) return true;\r\n");

        (result.Before, result.After).ShouldBe(("items.Count() > 0", "items.Any()"));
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
        result.Error.ShouldNotBeNull();
    }

    [Fact]
    public void Given_partial_lines_without_the_file_When_extracted_Then_the_pair_is_still_trimmed()
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromSnippets("if (string.IsNullOrWhiteSpace(order.Title))", "if (order.Title.IsBlank())");

        (result.Before, result.After).ShouldBe(("string.IsNullOrWhiteSpace(order.Title)", "order.Title.IsBlank()"));
    }

    [Fact]
    public void Given_a_changed_literal_argument_When_extracted_Then_the_pair_is_the_enclosing_call()
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromSnippets("await Task.Delay(100);", "await Task.Delay(200);");

        (result.Before, result.After).ShouldBe(("Task.Delay(100)", "Task.Delay(200)"));
    }

    [Fact]
    public void Given_an_added_argument_When_extracted_Then_the_pair_is_the_enclosing_call()
    {
        SuggestionPairResult result = SuggestionPairExtractor.FromSnippets("Log(message);", "Log(message, level);");

        (result.Before, result.After).ShouldBe(("Log(message)", "Log(message, level)"));
    }
}
