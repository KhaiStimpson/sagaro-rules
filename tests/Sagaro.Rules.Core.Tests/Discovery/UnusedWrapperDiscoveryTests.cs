using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class UnusedWrapperDiscoveryTests
{
    private const string AttributedIsBlank = """
        using System.Diagnostics.CodeAnalysis;
        namespace Contoso.Common;
        public static class StringExtensions
        {
            public static bool IsBlank([NotNullWhen(false)] this string? value) => string.IsNullOrWhiteSpace(value);
        }
        """;

    [Fact]
    public async Task Given_a_wrapper_in_a_shared_project_When_other_projects_call_the_api_directly_Then_calls_are_counted_across_projects()
    {
        TestSolution solution = DiscoveryFixtures.Contoso();

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        Suggestion suggestion = suggestions.Single(s => s.Kind == SuggestionKind.UnusedWrapper);
        suggestion.Evidence.Count.ShouldBe(3);
        suggestion.Evidence.Locations.Select(l => RulePaths.FileName(l.FilePath)).ShouldBe(["Invoice.cs", "OrdersController.cs", "Order.cs"], ignoreOrder: true);
    }

    [Fact]
    public async Task Given_a_wrapper_that_call_sites_bypass_When_discovery_runs_Then_the_draft_replaces_the_api_with_the_wrapper()
    {
        TestSolution solution = DiscoveryFixtures.Contoso();

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        RuleDraft draft = suggestions.Single(s => s.Kind == SuggestionKind.UnusedWrapper).Draft.ShouldNotBeNull();
        draft.Title.ShouldBe("Use IsBlank() instead of string.IsNullOrWhiteSpace");
        draft.Match.ShouldBe("string.IsNullOrWhiteSpace($value:string$)");
        draft.Replace.ShouldBe("$value$.IsBlank()");
        draft.Usings.ShouldBe(["Contoso.Common"]);
        draft.ScopeProjects.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_project_that_cannot_see_the_wrapper_When_discovery_runs_Then_its_calls_are_not_counted_and_the_draft_is_scoped()
    {
        TestSolution solution = new TestSolution()
            .WithProject("Common", p => p.WithSource("StringExtensions.cs", AttributedIsBlank))
            .WithProject("App", p => p.References("Common").WithSource("A.cs", "public class A { public bool M(string s) => string.IsNullOrWhiteSpace(s); }"))
            .WithProject("Legacy", p => p.WithSource("L.cs", "public class L { public bool M(string s) => string.IsNullOrWhiteSpace(s) || string.IsNullOrWhiteSpace(s + s); }"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        Suggestion suggestion = suggestions.Single(s => s.Kind == SuggestionKind.UnusedWrapper);
        suggestion.Evidence.Count.ShouldBe(1);
        suggestion.Draft.ShouldNotBeNull().ScopeProjects.ShouldBe(["App", "Common"]);
    }

    [Fact]
    public async Task Given_a_wrapper_without_the_apis_nullability_attribute_When_discovery_runs_Then_the_suggestion_says_to_copy_it_first()
    {
        TestSolution solution = DiscoveryFixtures.Contoso();

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.Single(s => s.Kind == SuggestionKind.UnusedWrapper).Explanation
            .ShouldContain("first copy [NotNullWhen(false)] to IsBlank's value parameter");
    }

    [Fact]
    public async Task Given_a_wrapper_with_the_apis_nullability_attribute_When_discovery_runs_Then_the_suggestion_does_not_mention_nullability()
    {
        TestSolution solution = new TestSolution()
            .WithProject("Common", p => p.WithSource("StringExtensions.cs", AttributedIsBlank)
                .WithSource("A.cs", "public class A { public bool M(string s) => string.IsNullOrWhiteSpace(s); }"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldHaveSingleItem().Explanation.ShouldBe("IsBlank() wraps string.IsNullOrWhiteSpace(), but 1 call site in 1 file still calls it directly.");
    }

    [Fact]
    public async Task Given_an_existing_rule_that_replaces_with_the_wrapper_When_discovery_runs_Then_there_is_no_unused_wrapper_suggestion()
    {
        TestSolution solution = DiscoveryFixtures.Contoso()
            .WithRule(A.Rule().WithId("SR0001").Matching("string.IsNullOrWhiteSpace($value:string$)").ReplacingWith("$value$.IsBlank()"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldNotContain(s => s.Kind == SuggestionKind.UnusedWrapper);
    }

    [Fact]
    public async Task Given_a_wrapper_nobody_bypasses_When_discovery_runs_Then_there_is_no_unused_wrapper_suggestion()
    {
        TestSolution solution = new TestSolution()
            .WithProject("Common", p => p.WithSource("StringExtensions.cs", AttributedIsBlank)
                .WithSource("A.cs", "using Contoso.Common; public class A { public bool M(string s) => s.IsBlank(); }"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }
}
