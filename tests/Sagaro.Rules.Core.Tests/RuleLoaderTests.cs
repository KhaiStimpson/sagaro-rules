using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleLoaderTests
{
    [Fact]
    public void Given_a_repo_rule_and_a_project_rule_with_the_same_id_When_loaded_Then_the_project_rule_wins()
    {
        RuleFile repo = A.Rule().WithId("SR0002").WithSeverity("warning").InRepo().ToRuleFile();
        RuleFile project = A.Rule().WithId("SR0002").WithSeverity("error").InProject().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([repo, project]);

        result.Rules.ShouldHaveSingleItem().DiagnosticSeverity.ShouldBe(DiagnosticSeverity.Error);
    }

    [Fact]
    public void Given_a_project_rule_that_disables_a_repo_rule_When_loaded_Then_neither_is_active()
    {
        RuleFile repo = A.Rule().WithId("SR0002").InRepo().ToRuleFile();
        RuleFile project = A.Rule().WithId("SR0002").Disabled().InProject().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([repo, project]);

        result.Rules.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_yaml_file_outside_a_rules_folder_When_loaded_Then_it_is_skipped()
    {
        RuleFile elsewhere = A.Rule().InFolder(TestPaths.ProjectDirectory).ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([elsewhere]);

        result.Rules.ShouldBeEmpty();
        result.Errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("SR0001")]
    [InlineData("SR4999")]
    public void Given_an_id_in_the_pool_When_loaded_Then_the_rule_is_active(string id)
    {
        RuleFile file = A.Rule().WithId(id).ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([file]);

        result.Rules.ShouldHaveSingleItem().Id.ShouldBe(id);
    }

    [Theory]
    [InlineData("SR0000")]
    [InlineData("SR5000")]
    [InlineData("SR9000")]
    [InlineData("HR0001")]
    public void Given_an_id_outside_the_pool_When_loaded_Then_it_is_an_error_naming_the_range(string id)
    {
        RuleFile file = A.Rule().WithId(id).ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([file]);

        result.Rules.ShouldBeEmpty();
        result.Errors.ShouldHaveSingleItem().Message.ShouldContain("SR0001-SR4999");
    }

    [Fact]
    public void Given_additional_texts_When_loaded_Then_rule_files_among_them_are_read()
    {
        RuleBuilder rule = A.Rule().WithId("SR0042");
        AdditionalText ruleText = new InMemoryAdditionalText(rule.Path, rule.ToYaml());
        AdditionalText other = new InMemoryAdditionalText(TestPaths.ProjectDirectory + "appsettings.json", "{}");

        RuleLoadResult result = RuleLoader.Load([ruleText, other], CancellationToken.None);

        result.Rules.ShouldHaveSingleItem().Id.ShouldBe("SR0042");
    }
}
