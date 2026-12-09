using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class LayerRuleDraftTests
{
    [Fact]
    public void Given_a_forbid_draft_scoped_to_a_project_When_rendered_Then_it_parses_as_a_scoped_forbid_rule()
    {
        RuleDraft draft = new() { Title = "Keep Microsoft.EntityFrameworkCore out of Contoso.Domain" };
        draft.ForbidNamespaces.Add("Microsoft.EntityFrameworkCore");
        draft.ScopeProjects.Add("Contoso.Domain");

        Rule? rule = RuleParser.Parse(@"C:\repo\.sagaro\rules\SR0007-layer.yaml", RuleFileWriter.Render("SR0007", draft)).Rule;

        rule.ShouldNotBeNull();
        rule.Kind.ShouldBe(RuleKind.Forbid);
        rule.Forbid!.Namespaces.ShouldBe(["Microsoft.EntityFrameworkCore"]);
        rule.Scope!.Projects.ShouldBe(["Contoso.Domain"]);
        rule.Match.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_replace_draft_scoped_to_projects_When_rendered_Then_it_keeps_match_and_adds_scope()
    {
        RuleDraft draft = new() { Title = "Use IsBlank()", Match = "string.IsNullOrWhiteSpace($value:string$)", Replace = "$value$.IsBlank()" };
        draft.ScopeProjects.Add("App");
        draft.ScopeProjects.Add("Common");

        Rule? rule = RuleParser.Parse(@"C:\repo\.sagaro\rules\SR0001-isblank.yaml", RuleFileWriter.Render("SR0001", draft)).Rule;

        rule.ShouldNotBeNull();
        rule.Match.ShouldBe("string.IsNullOrWhiteSpace($value:string$)");
        rule.Replace.ShouldBe("$value$.IsBlank()");
        rule.Scope!.Projects.ShouldBe(["App", "Common"]);
    }
}
