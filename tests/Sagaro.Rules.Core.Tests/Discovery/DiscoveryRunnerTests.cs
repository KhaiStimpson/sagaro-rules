using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class DiscoveryRunnerTests
{
    [Fact]
    public async Task Given_the_Contoso_solution_When_discovery_runs_Then_every_heuristic_finds_its_suggestion()
    {
        TestSolution solution = DiscoveryFixtures.Contoso();

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.Select(s => s.Title).ShouldBe(
        [
            "Use IsBlank() instead of string.IsNullOrWhiteSpace",
            "IsBlank() drops the nullability attributes of string.IsNullOrWhiteSpace",
            "Use string.Empty instead of \"\"",
            "Use .Any() instead of .Count() > 0",
            "Use DateTime.UtcNow instead of DateTime.Now",
            "Keep Microsoft.EntityFrameworkCore out of Contoso.Orders.Domain",
        ],
        ignoreOrder: true);
    }

    [Fact]
    public async Task Given_the_same_solution_When_discovery_runs_twice_Then_the_ids_and_order_are_the_same()
    {
        TestSolution solution = DiscoveryFixtures.Contoso();

        IReadOnlyList<Suggestion> first = await solution.DiscoverAsync();
        IReadOnlyList<Suggestion> second = await solution.DiscoverAsync();

        second.Select(s => s.Id).ShouldBe(first.Select(s => s.Id));
    }

    [Fact]
    public async Task Given_more_call_sites_When_discovery_runs_again_Then_the_suggestion_keeps_its_id()
    {
        string before = (await DiscoveryFixtures.Contoso().DiscoverAsync()).Single(s => s.Kind == SuggestionKind.UnusedWrapper).Id;
        TestSolution grown = DiscoveryFixtures.Contoso()
            .WithProject("Contoso.Tools", p => p.References("Contoso.Common").WithSource("T.cs", "public class T { public bool M(string s) => string.IsNullOrWhiteSpace(s); }"));

        string after = (await grown.DiscoverAsync()).Single(s => s.Kind == SuggestionKind.UnusedWrapper).Id;

        after.ShouldBe(before);
    }

    [Fact]
    public async Task Given_the_Contoso_solution_When_discovery_runs_Then_every_suggestion_has_a_distinct_id_prefixed_with_its_kind()
    {
        TestSolution solution = DiscoveryFixtures.Contoso();

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.Select(s => s.Id).Distinct().Count().ShouldBe(suggestions.Count);
        suggestions.ShouldContain(s => s.Kind == SuggestionKind.LayerLeak && s.Id.StartsWith("layer-leak-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_dismissed_yaml_in_the_repo_When_discovery_runs_Then_the_dismissed_suggestion_does_not_come_back()
    {
        Suggestion leak = (await DiscoveryFixtures.Contoso().DiscoverAsync()).Single(s => s.Kind == SuggestionKind.LayerLeak);
        TestSolution solution = DiscoveryFixtures.Contoso()
            .WithRepoFile(@".sagaro\dismissed.yaml", DismissalFile.Render([DismissedSuggestion.From(leak)]));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldNotContain(s => s.Id == leak.Id);
        suggestions.Count.ShouldBe(5);
    }

    [Fact]
    public async Task Given_dismissed_ids_in_the_options_When_discovery_runs_Then_those_suggestions_are_skipped()
    {
        IReadOnlyList<Suggestion> all = await DiscoveryFixtures.Contoso().DiscoverAsync();
        DiscoveryOptions options = new();
        foreach (Suggestion s in all.Where(s => s.Kind == SuggestionKind.Inconsistency))
        {
            options.DismissedIds.Add(s.Id);
        }

        IReadOnlyList<Suggestion> suggestions = await DiscoveryFixtures.Contoso().DiscoverAsync(options);

        suggestions.ShouldNotContain(s => s.Kind == SuggestionKind.Inconsistency);
    }

    [Fact]
    public async Task Given_plain_compilations_When_discovery_runs_Then_it_finds_the_same_suggestions_as_for_the_solution()
    {
        Solution solution = DiscoveryFixtures.Contoso().Build();
        List<DiscoveryProject> projects = [];
        foreach (Project project in solution.Projects)
        {
            projects.Add(DiscoveryProject.FromCompilation((await project.GetCompilationAsync(TestContext.Current.CancellationToken))!, project.FilePath));
        }

        IReadOnlyList<Suggestion> fromCompilations = await DiscoveryRunner.RunAsync(projects, new DiscoveryOptions(), TestContext.Current.CancellationToken);
        IReadOnlyList<Suggestion> fromSolution = await DiscoveryRunner.RunAsync(solution, new DiscoveryOptions(), TestContext.Current.CancellationToken);

        fromCompilations.Select(s => s.Id).ShouldBe(fromSolution.Select(s => s.Id));
    }
}
