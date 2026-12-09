using Sagaro.Rules.Core.Docs;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests.Docs;

public sealed class RuleDocsRendererTests
{
    [Fact]
    public void Given_a_rule_with_a_message_When_rendered_Then_the_page_opens_with_the_title_and_the_message_as_the_plain_answer()
    {
        Rule rule = Parse(A.Rule().WithId("SR0002").WithTitle("Don't use DateTime.Now").WithMessage("Use IClock.Now instead"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldStartWith("# SR0002: Don't use DateTime.Now\n\n**Use IClock.Now instead.**\n");
    }

    [Fact]
    public void Given_a_message_with_placeholders_When_rendered_Then_they_read_as_names()
    {
        Rule rule = Parse(A.Rule().Matching("string.IsNullOrWhiteSpace($value:string$)").WithMessage("Use $value$.IsBlank()"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("**Use ‹value›.IsBlank().**");
    }

    [Fact]
    public void Given_a_replace_rule_When_rendered_Then_it_shows_the_pattern_the_fix_and_the_usings()
    {
        Rule rule = Parse(A.Rule()
            .Matching("string.IsNullOrWhiteSpace($value:string$)")
            .ReplacingWith("$value$.IsBlank()")
            .WithUsing("Contoso.Extensions"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("## What it looks for\n\n```csharp\nstring.IsNullOrWhiteSpace($value:string$)\n```");
        page.ShouldContain("- `$value:string$` is any `string` expression.");
        page.ShouldContain("## The fix\n\n");
        page.ShouldContain("```csharp\n$value$.IsBlank()\n```");
        page.ShouldContain("`using Contoso.Extensions;`");
        page.ShouldContain("| Kind | Replace (`match` + `replace`)");
    }

    [Fact]
    public void Given_a_ban_rule_When_rendered_Then_it_says_there_is_no_automatic_fix()
    {
        Rule rule = Parse(A.Rule());

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("There is no automatic fix");
        page.ShouldNotContain("## The fix");
    }

    [Fact]
    public void Given_examples_When_rendered_Then_bad_and_good_are_code_blocks()
    {
        Rule rule = Parse(A.Rule().WithExamples("var t = DateTime.Now;", "var t = clock.Now;"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("Flagged:\n\n```csharp\nvar t = DateTime.Now;\n```");
        page.ShouldContain("Fine:\n\n```csharp\nvar t = clock.Now;\n```");
    }

    [Fact]
    public void Given_code_that_contains_a_fence_When_rendered_Then_the_fence_is_longer()
    {
        Rule rule = Parse(A.Rule().WithExamples("string s = \"```\";", null));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("````csharp\nstring s = \"```\";\n````");
    }

    [Fact]
    public void Given_a_scoped_rule_When_rendered_Then_the_scope_is_listed()
    {
        Rule rule = Parse(A.Rule().Including("src/**").Excluding("**/Generated/**").InProjects("Contoso.Domain*"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("- Files matching `src/**`");
        page.ShouldContain("- Except files matching `**/Generated/**`");
        page.ShouldContain("- Only in projects (assembly names) matching `Contoso.Domain*`");
    }

    [Fact]
    public void Given_a_require_rule_When_rendered_Then_it_lists_the_attributes()
    {
        Rule rule = Parse(A.Rule().Requiring("class", "Microsoft.AspNetCore.Authorization.AuthorizeAttribute", "Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("Every class must carry at least one of these attributes:");
        page.ShouldContain("- `[Microsoft.AspNetCore.Authorization.Authorize]`");
        page.ShouldContain("- `[Microsoft.AspNetCore.Authorization.AllowAnonymous]`");
    }

    [Fact]
    public void Given_a_forbid_rule_When_rendered_Then_it_lists_the_namespaces()
    {
        Rule rule = Parse(A.Rule().Forbidding("Microsoft.EntityFrameworkCore"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("No use of a type or member from this namespace");
        page.ShouldContain("- `Microsoft.EntityFrameworkCore`");
    }

    [Fact]
    public void Given_a_rule_file_path_When_rendered_relative_to_the_repo_Then_the_file_is_shown_relative_with_forward_slashes()
    {
        Rule rule = Parse(A.Rule().WithId("SR0004").InProject().NamedFile("SR0004-no-result.yaml"));

        string page = RuleDocsRenderer.Render(rule, TestPaths.RepoRoot);

        page.ShouldContain("| Rule file | `src/Test/.sagaro/rules/SR0004-no-result.yaml` |");
        page.ShouldContain("set `enabled: false` in `SR0004-no-result.yaml`");
    }

    [Fact]
    public void Given_a_rule_When_rendered_Then_it_says_how_to_override_it_by_id()
    {
        Rule rule = Parse(A.Rule().WithId("SR0042").WithSeverity("error"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("| Severity | error (the default; `.editorconfig` can change it) |");
        page.ShouldContain("dotnet_diagnostic.SR0042.severity = suggestion");
        page.ShouldContain("#pragma warning disable SR0042");
        page.ShouldContain(RuleIds.HelpUrlBase + "rule.md");
    }

    [Fact]
    public void Given_a_help_url_When_rendered_Then_it_is_linked()
    {
        Rule rule = Parse(A.Rule().WithHelpUrl("https://wiki.contoso.com/SR0001"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("| More | <https://wiki.contoso.com/SR0001> |");
    }

    [Fact]
    public void Given_a_disabled_rule_When_rendered_Then_the_page_says_it_is_off()
    {
        Rule rule = Parse(A.Rule().Disabled());

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldContain("This rule is switched off (`enabled: false`)");
    }

    [Fact]
    public void Given_a_title_with_markdown_characters_When_rendered_Then_they_are_escaped()
    {
        Rule rule = Parse(A.Rule().WithTitle("No *magic* [strings]"));

        string page = RuleDocsRenderer.Render(rule);

        page.ShouldStartWith("# SR0001: No \\*magic\\* \\[strings\\]\n");
    }

    [Fact]
    public void Given_a_rule_file_When_naming_its_page_Then_it_is_the_file_name_with_md()
    {
        Rule rule = Parse(A.Rule().WithId("SR0002").NamedFile("SR0002-no-datetime-now.yaml"));

        RuleDocsRenderer.PageName(rule).ShouldBe("SR0002-no-datetime-now.md");
    }

    private static Rule Parse(RuleBuilder builder)
    {
        RuleFile file = builder.ToRuleFile();
        return RuleParser.Parse(file.Path, file.Text).Rule.ShouldNotBeNull();
    }
}
