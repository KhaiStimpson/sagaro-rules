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
    public async Task Given_a_domain_project_using_EF_Core_in_one_file_When_discovery_runs_Then_it_suggests_forbidding_EF_Core_there()
    {
        TestSolution solution = DiscoveryFixtures.Contoso();

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        Suggestion suggestion = suggestions.Single(s => s.Kind == SuggestionKind.LayerLeak);
        RuleDraft draft = suggestion.Draft.ShouldNotBeNull();
        draft.ForbidNamespaces.ShouldBe(["Microsoft.EntityFrameworkCore"]);
        draft.ScopeProjects.ShouldBe(["Contoso.Orders.Domain"]);
        draft.Match.ShouldBe("");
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

    [Fact]
    public async Task Given_a_domain_project_using_EF_Core_in_one_file_When_discovery_runs_Then_the_evidence_names_the_file_and_the_sibling()
    {
        TestSolution solution = DiscoveryFixtures.Contoso();

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        Suggestion suggestion = suggestions.Single(s => s.Kind == SuggestionKind.LayerLeak);
        suggestion.Title.ShouldBe("Keep Microsoft.EntityFrameworkCore out of Contoso.Orders.Domain");
        suggestion.Explanation.ShouldBe(
            "Contoso.Orders.Domain uses Microsoft.EntityFrameworkCore in only 1 of its 12 files (OrderConfiguration.cs), "
            + "and its sibling Contoso.Billing.Domain never does. Forbid it in Contoso.Orders.Domain?");
        suggestion.Evidence.Locations.ShouldAllBe(l => l.FilePath.EndsWith("OrderConfiguration.cs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_domain_project_using_EF_Core_in_many_files_When_discovery_runs_Then_there_is_no_suggestion()
    {
        TestSolution solution = new TestSolution().WithProject("Contoso.Domain", p => WithPlainFiles(
            p.ReferencesAssembly(TestAssemblies.EntityFrameworkCore)
                .WithSource("A.cs", EfConfiguration)
                .WithSource("B.cs", EfConfiguration.Replace("Thing", "Other", StringComparison.Ordinal))
                .WithSource("C.cs", EfConfiguration.Replace("Thing", "Third", StringComparison.Ordinal)),
            20));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_domain_project_with_few_files_When_one_uses_EF_Core_Then_there_is_no_suggestion()
    {
        TestSolution solution = new TestSolution().WithProject("Contoso.Domain", p => WithPlainFiles(
            p.ReferencesAssembly(TestAssemblies.EntityFrameworkCore).WithSource("A.cs", EfConfiguration),
            4));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_project_that_is_not_a_core_layer_When_it_uses_EF_Core_in_one_file_Then_there_is_no_suggestion()
    {
        TestSolution solution = new TestSolution().WithProject("Contoso.Infrastructure", p => WithPlainFiles(
            p.ReferencesAssembly(TestAssemblies.EntityFrameworkCore).WithSource("A.cs", EfConfiguration),
            12));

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
