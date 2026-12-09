using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleFileWriterTests
{
    [Fact]
    public void Given_existing_rule_files_When_picking_an_id_Then_the_lowest_free_id_is_used()
    {
        string[] existing = [TestPaths.RepoRules + "SR0001-a.yaml", "SR0003-c.yaml", TestPaths.ProjectRules + "notes.md"];

        string id = RuleFileWriter.NextFreeId(existing);

        id.ShouldBe("SR0002");
    }

    [Fact]
    public void Given_a_draft_When_rendered_and_parsed_back_Then_the_rule_round_trips()
    {
        RuleDraft draft = new()
        {
            Title = "Use \"IsBlank\"",
            Message = "Use $value$.IsBlank()",
            Match = "string.IsNullOrWhiteSpace($value:string$)",
            Replace = "$value$.IsBlank()",
            CreatedFrom = "Code.cs: string.IsNullOrWhiteSpace(a)",
        };
        draft.Usings.Add("Contoso.Extensions");

        RuleParseResult parsed = RuleParser.Parse(TestPaths.RepoRules + "SR0005.yaml", RuleFileWriter.Render("SR0005", draft));

        parsed.Errors.ShouldBeEmpty();
        Rule rule = parsed.Rule.ShouldNotBeNull();
        rule.Id.ShouldBe("SR0005");
        rule.Title.ShouldBe("Use \"IsBlank\"");
        rule.Match.ShouldBe(draft.Match);
        rule.Replace.ShouldBe(draft.Replace);
        rule.Usings.ShouldBe(["Contoso.Extensions"]);
    }

    [Fact]
    public void Given_a_title_When_naming_the_file_Then_it_is_the_id_and_a_slug()
    {
        string fileName = RuleFileWriter.FileName("SR0001", "Use IsBlank() instead of string.IsNullOrWhiteSpace");

        fileName.ShouldBe("SR0001-use-isblank-instead-of-string-isnullorwh.yaml");
    }
}
