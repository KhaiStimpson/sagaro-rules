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
    public void Given_a_draft_When_rendered_Then_the_schema_modeline_comes_first_and_the_created_by_comment_second()
    {
        RuleDraft draft = new() { Title = "No Now", Match = "System.DateTime.Now", CreatedFrom = "Code.cs" };

        string[] lines = RuleFileWriter.Render("SR0005", draft).Split('\n');

        lines[0].ShouldBe("# yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-rule.schema.json");
        lines[1].ShouldBe("# Created by Sagaro Rules from Code.cs");
        lines[2].ShouldBe("id: SR0005");
    }

    [Fact]
    public void Given_a_rule_without_a_header_comment_When_rendered_Then_it_still_starts_with_the_schema_modeline()
    {
        Rule rule = new() { Id = "SR0005", Title = "No Now", Match = "System.DateTime.Now" };

        string[] lines = RuleFileWriter.Render(rule).Split('\n');

        lines[0].ShouldBe(RuleFileWriter.SchemaModeline);
        lines[1].ShouldBe("id: SR0005");
    }

    [Fact]
    public void Given_a_title_When_naming_the_file_Then_it_is_the_id_and_a_slug()
    {
        string fileName = RuleFileWriter.FileName("SR0001", "Use IsBlank() instead of string.IsNullOrWhiteSpace");

        fileName.ShouldBe("SR0001-use-isblank-instead-of-string-isnullorwh.yaml");
    }
}
