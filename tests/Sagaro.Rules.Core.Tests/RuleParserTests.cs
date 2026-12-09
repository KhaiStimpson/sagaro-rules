using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleParserTests
{
    [Fact]
    public void Given_a_replace_rule_file_When_parsed_Then_every_field_is_read()
    {
        RuleFile file = A.Rule()
            .WithId("SR0001")
            .WithTitle("Use IsBlank()")
            .WithSeverity("error")
            .WithMessage("Use $value$.IsBlank()")
            .Matching("string.IsNullOrWhiteSpace($value:string$)")
            .ReplacingWith("$value$.IsBlank()")
            .WithUsing("Contoso.Extensions")
            .ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Errors.ShouldBeEmpty();
        Rule rule = result.Rule.ShouldNotBeNull();
        rule.Id.ShouldBe("SR0001");
        rule.Title.ShouldBe("Use IsBlank()");
        rule.DiagnosticSeverity.ShouldBe(DiagnosticSeverity.Error);
        rule.Message.ShouldBe("Use $value$.IsBlank()");
        rule.Match.ShouldBe("string.IsNullOrWhiteSpace($value:string$)");
        rule.Replace.ShouldBe("$value$.IsBlank()");
        rule.Usings.ShouldBe(["Contoso.Extensions"]);
    }

    [Fact]
    public void Given_a_rule_without_a_title_When_parsed_Then_the_id_is_the_title()
    {
        RuleFile file = A.Rule().WithId("SR0007").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Rule.ShouldNotBeNull().Title.ShouldBe("SR0007");
    }

    [Fact]
    public void Given_a_hash_inside_quotes_When_parsed_Then_it_is_kept_and_a_trailing_comment_is_dropped()
    {
        string yaml = "id: SR0001\nmatch: \"System.DateTime.Now\" # a comment\nmessage: \"Use C# time\"\n";

        RuleParseResult result = RuleParser.Parse(TestPaths.RepoRules + "SR0001.yaml", yaml);

        result.Rule.ShouldNotBeNull().Match.ShouldBe("System.DateTime.Now");
        result.Rule.Message.ShouldBe("Use C# time");
    }

    [Fact]
    public void Given_an_unknown_severity_When_parsed_Then_it_is_an_error()
    {
        RuleFile file = A.Rule().WithSeverity("loud").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Errors.ShouldHaveSingleItem().ShouldContain("unknown severity 'loud'");
    }

    [Fact]
    public void Given_a_file_without_an_id_When_parsed_Then_there_is_no_rule_and_an_error()
    {
        RuleParseResult result = RuleParser.Parse(TestPaths.RepoRules + "nameless.yaml", "match: System.DateTime.Now\n");

        result.Rule.ShouldBeNull();
        result.Errors.ShouldContain("missing 'id'");
    }

    [Fact]
    public void Given_an_unknown_key_When_parsed_Then_it_is_ignored()
    {
        RuleFile file = A.Rule().WithLine("helpUrl: https://wiki/SR0001").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Errors.ShouldBeEmpty();
    }
}
