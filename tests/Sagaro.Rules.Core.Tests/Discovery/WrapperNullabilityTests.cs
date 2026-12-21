using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class WrapperNullabilityTests
{
    private static TestSolution OneProject(string code) => new TestSolution().WithProject("Contoso.Orders", p => p.WithSource("Extensions.cs", code));

    [Theory]
    [InlineData("bool IsBlank(this string? value) => string.IsNullOrWhiteSpace(value)", "value", "[NotNullWhen(false)]")]
    [InlineData("bool HasText(this string? text) => !string.IsNullOrWhiteSpace(text)", "text", "[NotNullWhen(true)]")] // negated, so the attribute flips
    [InlineData("string? FileName(this string? file) => System.IO.Path.GetFileName(file)", null, "[return: NotNullIfNotNull(\"file\")]")] // named after the wrapper's parameter
    public async Task Given_a_wrapper_without_the_apis_nullability_attribute_When_discovery_runs_Then_it_names_the_attribute_and_parameter(
        string wrapper, string? parameter, string attribute)
    {
        TestSolution solution = OneProject($"public static class Extensions {{ public static {wrapper}; }}");

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        NullabilityGap gap = suggestions.Single(s => s.Kind == SuggestionKind.WrapperNullability).NullabilityGaps.ShouldHaveSingleItem();
        gap.ParameterName.ShouldBe(parameter);
        gap.AttributeText.ShouldBe(attribute);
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
}
