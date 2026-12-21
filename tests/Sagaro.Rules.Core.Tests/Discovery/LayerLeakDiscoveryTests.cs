using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class LayerLeakDiscoveryTests
{
    private const string EfConfiguration = """
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        public sealed class Thing { }
        public static class ThingConfiguration
        {
            public static void Configure(EntityTypeBuilder<Thing> builder) => builder.ToTable("Things");
        }
        """;

    private const string JsonUse = "public static class Json { public static string Of(object o) => Newtonsoft.Json.JsonConvert.SerializeObject(o); }";

    private static TestProject WithPlainFiles(TestProject project, int count)
    {
        for (int i = 1; i <= count; i++)
        {
            project.WithSource($"Plain{i}.cs", $"public sealed class Plain{i} {{ }}");
        }

        return project;
    }

    [Fact]
    public async Task Given_a_domain_project_using_EF_Core_in_one_file_When_discovery_runs_Then_it_suggests_forbidding_EF_Core_there_and_names_the_file_and_the_sibling()
    {
        TestSolution solution = DiscoveryFixtures.Contoso();

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        Suggestion suggestion = suggestions.Single(s => s.Kind == SuggestionKind.LayerLeak);
        RuleDraft draft = suggestion.Draft.ShouldNotBeNull();
        draft.ForbidNamespaces.ShouldBe(["Microsoft.EntityFrameworkCore"]);
        draft.ScopeProjects.ShouldBe(["Contoso.Orders.Domain"]);
        draft.Match.ShouldBe("");
        suggestion.Title.ShouldBe("Keep Microsoft.EntityFrameworkCore out of Contoso.Orders.Domain");
        suggestion.Explanation.ShouldBe(
            "Contoso.Orders.Domain uses Microsoft.EntityFrameworkCore in only 1 of its 12 files (OrderConfiguration.cs), "
            + "and its sibling Contoso.Billing.Domain never does. Forbid it in Contoso.Orders.Domain?");
        suggestion.Evidence.Locations.ShouldAllBe(l => l.FilePath.EndsWith("OrderConfiguration.cs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_an_existing_forbid_rule_for_that_project_When_discovery_runs_Then_there_is_no_layer_leak_suggestion()
    {
        TestSolution solution = DiscoveryFixtures.Contoso()
            .WithRepoFile(".sagaro/rules/SR0007-keep-ef-out-of-domain.yaml", """
                id: SR0007
                title: Keep EF Core out of the domain
                forbid:
                  namespaces: [Microsoft.EntityFrameworkCore]
                scope:
                  projects: ["*.Domain"]
                """);

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldNotContain(s => s.Kind == SuggestionKind.LayerLeak);
    }

    [Theory]
    [InlineData("SR0007", "severity: loud")] // doesn't load
    [InlineData("SR9999", "severity: error")] // not an id a rule can have
    [InlineData("SR0007", "message: $nope$")] // loads, but can't run
    public async Task Given_a_forbid_rule_that_is_broken_When_discovery_runs_Then_the_layer_leak_is_still_suggested(string id, string line)
    {
        TestSolution solution = DiscoveryFixtures.Contoso()
            .WithRepoFile($".sagaro/rules/{id}-keep-ef-out-of-domain.yaml", $"""
                id: {id}
                title: Keep EF Core out of the domain
                {line}
                forbid:
                  namespaces: [Microsoft.EntityFrameworkCore]
                """);

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldContain(s => s.Kind == SuggestionKind.LayerLeak);
    }

    [Theory]
    [InlineData("Contoso.Domain", 3, 20)] // EF Core is used in too many files to be a slip
    [InlineData("Contoso.Domain", 1, 4)] // the project is too small to tell
    [InlineData("Contoso.Infrastructure", 1, 12)] // not a core layer
    public async Task Given_EF_Core_use_that_is_not_clearly_a_leak_When_discovery_runs_Then_there_is_no_suggestion(string project, int filesUsingEf, int plainFiles)
    {
        TestSolution solution = new TestSolution().WithProject(project, p =>
        {
            p.ReferencesAssembly(TestAssemblies.EntityFrameworkCore);
            for (int i = 1; i <= filesUsingEf; i++)
            {
                p.WithSource($"Ef{i}.cs", EfConfiguration.Replace("Thing", $"Thing{i}", StringComparison.Ordinal));
            }

            WithPlainFiles(p, plainFiles);
        });

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_configured_core_layer_suffix_When_that_project_uses_EF_Core_in_one_file_Then_it_suggests_forbidding_it()
    {
        TestSolution solution = new TestSolution().WithProject("Contoso.Kernel", p => WithPlainFiles(
            p.ReferencesAssembly(TestAssemblies.EntityFrameworkCore).WithSource("A.cs", EfConfiguration),
            12));
        DiscoveryOptions options = new();
        options.CoreLayerSuffixes.Add("Kernel");

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync(options);

        suggestions.ShouldHaveSingleItem().Draft.ShouldNotBeNull().ScopeProjects.ShouldBe(["Contoso.Kernel"]);
    }

    [Fact]
    public async Task Given_sibling_projects_When_only_one_uses_a_package_namespace_in_one_file_Then_it_suggests_forbidding_it_there()
    {
        TestSolution solution = new TestSolution()
            .WithProject("Contoso.Orders.Api", p => WithPlainFiles(p.ReferencesAssembly(TestAssemblies.NewtonsoftJson).WithSource("Json.cs", JsonUse), 11))
            .WithProject("Contoso.Billing.Api", p => WithPlainFiles(p.ReferencesAssembly(TestAssemblies.NewtonsoftJson), 5));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        RuleDraft draft = suggestions.ShouldHaveSingleItem().Draft.ShouldNotBeNull();
        draft.ForbidNamespaces.ShouldBe(["Newtonsoft.Json"]);
        draft.ScopeProjects.ShouldBe(["Contoso.Orders.Api"]);
    }

    [Fact]
    public async Task Given_sibling_projects_When_both_use_a_package_namespace_Then_there_is_no_suggestion()
    {
        TestSolution solution = new TestSolution()
            .WithProject("Contoso.Orders.Api", p => WithPlainFiles(p.ReferencesAssembly(TestAssemblies.NewtonsoftJson).WithSource("Json.cs", JsonUse), 11))
            .WithProject("Contoso.Billing.Api", p => WithPlainFiles(p.ReferencesAssembly(TestAssemblies.NewtonsoftJson).WithSource("Json.cs", JsonUse), 11));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }
}
