using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class WrapperNullabilityTests
{
    private static TestSolution OneProject(string code) => new TestSolution().WithProject("Contoso.Orders", p => p.WithSource("Extensions.cs", code));

    [Fact]
    public async Task Given_the_prototype_IsBlank_without_NotNullWhen_When_discovery_runs_Then_it_names_the_missing_attribute_and_parameter()
    {
        TestSolution solution = OneProject(Snippets.IsBlankExtension);

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        NullabilityGap gap = suggestions.Single(s => s.Kind == SuggestionKind.WrapperNullability).NullabilityGaps.ShouldHaveSingleItem();
        gap.ParameterName.ShouldBe("value");
        gap.AttributeText.ShouldBe("[NotNullWhen(false)]");
    }

    [Fact]
    public async Task Given_the_prototype_IsBlank_without_NotNullWhen_When_discovery_runs_Then_it_warns_that_rewritten_calls_get_nullable_warnings()
    {
        TestSolution solution = OneProject(Snippets.IsBlankExtension);

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        Suggestion suggestion = suggestions.Single(s => s.Kind == SuggestionKind.WrapperNullability);
        suggestion.Title.ShouldBe("IsBlank() drops the nullability attributes of string.IsNullOrWhiteSpace");
        suggestion.Explanation.ShouldBe(
            "IsBlank's value parameter is missing [NotNullWhen(false)], which string.IsNullOrWhiteSpace has. "
            + "Call sites rewritten to IsBlank() would get nullable warnings (CS8604). Copy [NotNullWhen(false)] to IsBlank's value parameter.");
    }

    [Fact]
    public async Task Given_the_sample_IsBlank_that_has_NotNullWhen_When_discovery_runs_Then_there_is_no_nullability_suggestion()
    {
        TestSolution solution = OneProject(RepoFiles.Read("samples/Contoso.Orders/Extensions/StringExtensions.cs"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldNotContain(s => s.Kind == SuggestionKind.WrapperNullability);
    }

    [Fact]
    public async Task Given_a_negated_wrapper_When_discovery_runs_Then_the_attribute_to_copy_is_flipped()
    {
        TestSolution solution = OneProject("""
            public static class StringExtensions
            {
                public static bool HasText(this string? text) => !string.IsNullOrWhiteSpace(text);
            }
            """);

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        NullabilityGap gap = suggestions.Single(s => s.Kind == SuggestionKind.WrapperNullability).NullabilityGaps.ShouldHaveSingleItem();
        gap.ParameterName.ShouldBe("text");
        gap.AttributeText.ShouldBe("[NotNullWhen(true)]");
    }

    [Fact]
    public async Task Given_a_wrapper_that_returns_the_apis_result_When_the_api_has_a_return_attribute_Then_it_is_copied_with_the_wrappers_parameter_name()
    {
        TestSolution solution = OneProject("""
            public static class PathExtensions
            {
                public static string? FileName(this string? file) => System.IO.Path.GetFileName(file);
            }
            """);

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        NullabilityGap gap = suggestions.Single(s => s.Kind == SuggestionKind.WrapperNullability).NullabilityGaps.ShouldHaveSingleItem();
        gap.ParameterName.ShouldBeNull();
        gap.AttributeText.ShouldBe("[return: NotNullIfNotNull(\"file\")]");
    }
}
