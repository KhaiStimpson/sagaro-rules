using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class LayerRuleDraftTests
{
    [Fact]
    public void Given_a_forbid_draft_scoped_to_a_project_When_rendered_Then_it_writes_forbid_and_scope_instead_of_match()
    {
        RuleDraft draft = new() { Title = "Keep Microsoft.EntityFrameworkCore out of Contoso.Domain" };
        draft.ForbidNamespaces.Add("Microsoft.EntityFrameworkCore");
        draft.ScopeProjects.Add("Contoso.Domain");

        string yaml = RuleFileWriter.Render("SR0007", draft);

        yaml.ShouldContain("forbid:\n  namespaces: [Microsoft.EntityFrameworkCore]\n");
        yaml.ShouldContain("scope:\n  projects: [\"Contoso.Domain\"]\n");
        yaml.ShouldNotContain("match:");
    }

    [Fact]
    public void Given_a_replace_draft_scoped_to_projects_When_rendered_Then_it_keeps_match_and_adds_scope()
    {
        RuleDraft draft = new() { Title = "Use IsBlank()", Match = "string.IsNullOrWhiteSpace($value:string$)", Replace = "$value$.IsBlank()" };
        draft.ScopeProjects.Add("App");
        draft.ScopeProjects.Add("Common");

        string yaml = RuleFileWriter.Render("SR0001", draft);

        yaml.ShouldContain("match: \"string.IsNullOrWhiteSpace($value:string$)\"\n");
        yaml.ShouldContain("scope:\n  projects: [\"App\", \"Common\"]\n");
    }
}
