using Sagaro.Rules.Package.Tests.Infrastructure;

namespace Sagaro.Rules.Package.Tests;

/// <summary>
/// samples/PackageConsumer, built from the packed Sagaro.Rules with a PackageReference and nothing else:
/// repo rules in .sagaro/rules, Contoso.Billing's own .sagaro/rules (an SR0101 override and a project-only SR0102).
/// </summary>
[Trait("Category", "Integration")]
public sealed class ConsumerBuildTests(PackageFixture fixture)
{
    [Fact]
    public async Task Given_the_package_When_building_the_consumer_Then_the_build_succeeds()
    {
        ConsumerBuild build = await fixture.ConsumerAsync();

        build.Result.ExitCode.ShouldBe(0, build.Result.Output);
    }

    [Fact]
    public async Task Given_a_repo_rule_When_building_the_consumer_Then_it_is_reported_in_every_project()
    {
        ConsumerBuild build = await fixture.ConsumerAsync();

        build.Diagnostics.Where(d => d.Id == "SR0100").Select(d => d.Project).Order(StringComparer.Ordinal)
            .ShouldBe(["Contoso.Billing", "Contoso.Roslyn48", "Contoso.Shipping"]);
    }

    [Theory]
    [InlineData("Contoso.Billing", "IAuditLog")]
    [InlineData("Contoso.Shipping", "ILogger")]
    public async Task Given_a_project_rule_with_a_repo_rule_id_When_building_the_consumer_Then_it_wins_in_its_project_only(string project, string advice)
    {
        ConsumerBuild build = await fixture.ConsumerAsync();

        build.Diagnostics.Single(d => d.Id == "SR0101" && d.Project == project).Message.ShouldContain(advice);
    }

    [Fact]
    public async Task Given_a_project_only_rule_When_building_the_consumer_Then_it_is_reported_only_in_that_project()
    {
        ConsumerBuild build = await fixture.ConsumerAsync();

        build.Diagnostics.Where(d => d.Id == "SR0102").Select(d => d.Project).ShouldBe(["Contoso.Billing"]);
    }

    [Fact]
    public async Task Given_the_consumer_rule_files_When_building_Then_none_is_reported_as_invalid()
    {
        ConsumerBuild build = await fixture.ConsumerAsync();

        build.Diagnostics.Where(d => d.Id == "SR9999").ShouldBeEmpty();
    }
}
