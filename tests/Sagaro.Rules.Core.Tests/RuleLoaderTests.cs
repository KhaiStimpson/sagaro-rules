using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleLoaderTests
{
    [Fact]
    public void Given_a_repo_rule_and_a_project_rule_with_the_same_id_When_loaded_Then_the_project_rule_wins_and_it_is_not_a_duplicate()
    {
        RuleFile repo = A.Rule().WithId("SR0002").WithSeverity("warning").InRepo().ToRuleFile();
        RuleFile project = A.Rule().WithId("SR0002").WithSeverity("error").InProject().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([repo, project]);

        result.Rules.ShouldHaveSingleItem().DiagnosticSeverity.ShouldBe(DiagnosticSeverity.Error);
        result.Errors.ShouldBeEmpty();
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
    public void Given_an_id_outside_the_pool_When_loaded_Then_the_error_says_which_ids_are_allowed_and_reserved(string id)
    {
        RuleFile file = A.Rule().WithId(id).ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([file]);

        result.Rules.ShouldBeEmpty();
        result.Errors.ShouldHaveSingleItem().Message.ShouldBe(
            $"Id '{id}' can't be used: rule ids must be SR0001-SR4999 (SR9000 and SR9999 are reserved for Sagaro Rules itself). Change it to an unused id in that range, e.g. SR0001.");
    }

    [Fact]
    public void Given_additional_texts_When_loaded_Then_rule_files_among_them_are_read()
    {
        RuleBuilder rule = A.Rule().WithId("SR0042");
        AdditionalText ruleText = new InMemoryAdditionalText(rule.Path, rule.ToYaml());
        AdditionalText other = new InMemoryAdditionalText(TestPaths.ProjectDirectory + "appsettings.json", "{}");

        RuleLoadResult result = RuleLoader.Load([ruleText, other], options: null, CancellationToken.None);

        result.Rules.ShouldHaveSingleItem().Id.ShouldBe("SR0042");
    }

    [Fact]
    public void Given_two_files_in_one_rules_folder_with_the_same_id_When_loaded_Then_neither_runs_and_both_get_an_error_with_a_free_id()
    {
        RuleFile first = A.Rule().WithId("SR0001").NamedFile("SR0001-a.yaml").ToRuleFile();
        RuleFile second = A.Rule().WithId("SR0001").NamedFile("SR0001-b.yaml").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([first, second]);

        result.Rules.ShouldBeEmpty();
        result.Errors.Select(e => e.Path).ShouldBe([first.Path, second.Path], ignoreOrder: true);
        result.Errors.ShouldAllBe(e => e.Line == 1 && e.Message ==
            "SR0001 is claimed by 2 rule files at the same level (SR0001-a.yaml and SR0001-b.yaml), so none of them runs. Give all but one of them another id; SR0002 is free.");
    }

    [Fact]
    public void Given_two_project_folders_at_the_same_depth_claiming_one_id_When_loaded_Then_both_are_reported_with_full_paths()
    {
        RuleFile first = A.Rule().WithId("SR0002").InFolder(@"C:\repo\src\A\.sagaro\rules\").ToRuleFile();
        RuleFile second = A.Rule().WithId("SR0002").InFolder(@"C:\repo\src\B\.sagaro\rules\").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([first, second]);

        result.Errors.Length.ShouldBe(2);
        result.Errors[0].Message.ShouldContain(first.Path);
        result.Errors[0].Message.ShouldContain(second.Path);
    }

    [Fact]
    public void Given_a_rule_with_only_an_unknown_key_problem_When_loaded_Then_it_runs()
    {
        RuleFile file = A.Rule().WithLine("colour: red").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([file]);

        result.Rules.ShouldHaveSingleItem();
        result.Errors.ShouldHaveSingleItem().IsWarning.ShouldBeTrue();
    }
}
