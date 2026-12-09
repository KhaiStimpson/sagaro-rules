using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleLoaderDuplicateTests
{
    [Fact]
    public void Given_two_files_in_one_rules_folder_with_the_same_id_When_loaded_Then_neither_runs()
    {
        RuleFile first = A.Rule().WithId("SR0002").NamedFile("SR0002-a.yaml").ToRuleFile();
        RuleFile second = A.Rule().WithId("SR0002").NamedFile("SR0002-b.yaml").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([first, second]);

        result.Rules.ShouldBeEmpty();
    }

    [Fact]
    public void Given_two_files_in_one_rules_folder_with_the_same_id_When_loaded_Then_both_files_get_an_error_naming_both()
    {
        RuleFile first = A.Rule().WithId("SR0002").NamedFile("SR0002-a.yaml").ToRuleFile();
        RuleFile second = A.Rule().WithId("SR0002").NamedFile("SR0002-b.yaml").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([first, second]);

        result.Errors.Select(e => e.Path).ShouldBe([first.Path, second.Path], ignoreOrder: true);
        result.Errors.ShouldAllBe(e => e.Message.StartsWith("SR0002 is claimed by 2 rule files at the same level (SR0002-a.yaml and SR0002-b.yaml)", StringComparison.Ordinal));
    }

    [Fact]
    public void Given_a_duplicate_id_When_loaded_Then_the_error_suggests_a_free_id_and_points_at_the_id_line()
    {
        RuleFile first = A.Rule().WithId("SR0001").NamedFile("SR0001-a.yaml").ToRuleFile();
        RuleFile second = A.Rule().WithId("SR0001").NamedFile("SR0001-b.yaml").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([first, second]);

        result.Errors[0].Message.ShouldEndWith("SR0002 is free.");
        result.Errors[0].Line.ShouldBe(1);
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
    public void Given_the_same_id_in_a_repo_and_a_project_folder_When_loaded_Then_it_is_not_a_duplicate()
    {
        RuleFile repo = A.Rule().WithId("SR0002").InRepo().ToRuleFile();
        RuleFile project = A.Rule().WithId("SR0002").InProject().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([repo, project]);

        result.Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_broken_project_rule_overriding_a_repo_rule_When_loaded_Then_neither_runs()
    {
        RuleFile repo = A.Rule().WithId("SR0002").InRepo().ToRuleFile();
        RuleFile project = A.Rule().WithId("SR0002").WithSeverity("loud").InProject().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([repo, project]);

        result.Rules.ShouldBeEmpty();
    }

    [Fact]
    public void Given_an_id_outside_the_pool_When_loaded_Then_the_error_says_which_ids_are_reserved()
    {
        RuleFile file = A.Rule().WithId("SR9000").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([file]);

        result.Errors.ShouldHaveSingleItem().Message.ShouldBe(
            "Id 'SR9000' can't be used: rule ids must be SR0001-SR4999 (SR9000 and SR9999 are reserved for Sagaro Rules itself). Change it to an unused id in that range, e.g. SR0001.");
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
