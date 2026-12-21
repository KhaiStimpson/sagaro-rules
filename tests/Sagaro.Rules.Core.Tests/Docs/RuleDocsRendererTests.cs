using Sagaro.Rules.Core.Docs;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests.Docs;

public sealed class RuleDocsRendererTests
{
    public static TheoryData<RuleBuilder, string> Openings() => new()
    {
        new TheoryDataRow<RuleBuilder, string>(
            A.Rule().WithId("SR0002").WithTitle("Don't use DateTime.Now").WithMessage("Use IClock.Now instead"),
            "# SR0002: Don't use DateTime.Now\n\n**Use IClock.Now instead.**\n") { Label = "the message is the plain answer" },
        new TheoryDataRow<RuleBuilder, string>(
            A.Rule().WithTitle("Use IsBlank").Matching("string.IsNullOrWhiteSpace($value:string$)").WithMessage("Use $value$.IsBlank()"),
            "# SR0001: Use IsBlank\n\n**Use ‹value›.IsBlank().**\n") { Label = "placeholders read as names" },
        new TheoryDataRow<RuleBuilder, string>(
            A.Rule().WithTitle("No *magic* [strings]"),
            "# SR0001: No \\*magic\\* \\[strings\\]\n") { Label = "markdown characters are escaped" },
    };

    [Theory]
    [MemberData(nameof(Openings))]
    public void Given_a_rule_When_rendered_Then_the_page_opens_with_the_title_and_the_plain_answer(RuleBuilder rule, string opening)
    {
        string page = RuleDocsRenderer.Render(Parse(rule));

        page.ShouldStartWith(opening);
    }

    public static TheoryData<RuleBuilder, string[]> Sections() => new()
    {
        new TheoryDataRow<RuleBuilder, string[]>(
            A.Rule().Matching("string.IsNullOrWhiteSpace($value:string$)").ReplacingWith("$value$.IsBlank()").WithUsing("Contoso.Extensions"),
            [
                "## What it looks for\n\n```csharp\nstring.IsNullOrWhiteSpace($value:string$)\n```",
                "- `$value:string$` is any `string` expression.",
                "## The fix\n\n",
                "```csharp\n$value$.IsBlank()\n```",
                "`using Contoso.Extensions;`",
                "| Kind | Replace (`match` + `replace`)",
            ]) { Label = "replace" },
        new TheoryDataRow<RuleBuilder, string[]>(
            A.Rule().Requiring("class", "Microsoft.AspNetCore.Authorization.AuthorizeAttribute", "Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute"),
            [
                "Every class must carry at least one of these attributes:",
                "- `[Microsoft.AspNetCore.Authorization.Authorize]`",
                "- `[Microsoft.AspNetCore.Authorization.AllowAnonymous]`",
            ]) { Label = "require" },
        new TheoryDataRow<RuleBuilder, string[]>(
            A.Rule().Forbidding("Microsoft.EntityFrameworkCore"),
            ["No use of a type or member from this namespace", "- `Microsoft.EntityFrameworkCore`"]) { Label = "forbid" },
        new TheoryDataRow<RuleBuilder, string[]>(
            A.Rule().WithExamples("var t = DateTime.Now;", "var t = clock.Now;"),
            ["Flagged:\n\n```csharp\nvar t = DateTime.Now;\n```", "Fine:\n\n```csharp\nvar t = clock.Now;\n```"]) { Label = "examples" },
        new TheoryDataRow<RuleBuilder, string[]>(
            A.Rule().WithExamples("string s = \"```\";", null),
            ["````csharp\nstring s = \"```\";\n````"]) { Label = "code that contains a fence gets a longer fence" },
        new TheoryDataRow<RuleBuilder, string[]>(
            A.Rule().Including("src/**").Excluding("**/Generated/**").InProjects("Contoso.Domain*"),
            [
                "- Files matching `src/**`",
                "- Except files matching `**/Generated/**`",
                "- Only in projects (assembly names) matching `Contoso.Domain*`",
            ]) { Label = "scope" },
        new TheoryDataRow<RuleBuilder, string[]>(
            A.Rule().WithId("SR0042").WithSeverity("error"),
            [
                "| Severity | error (the default; `.editorconfig` can change it) |",
                "dotnet_diagnostic.SR0042.severity = suggestion",
                "#pragma warning disable SR0042",
                RuleIds.HelpUrlBase + "rule.md",
            ]) { Label = "how to override it by id" },
        new TheoryDataRow<RuleBuilder, string[]>(
            A.Rule().WithHelpUrl("https://wiki.contoso.com/SR0001"),
            ["| More | <https://wiki.contoso.com/SR0001> |"]) { Label = "help url" },
        new TheoryDataRow<RuleBuilder, string[]>(
            A.Rule().Disabled(),
            ["This rule is switched off (`enabled: false`)"]) { Label = "disabled" },
    };

    [Theory]
    [MemberData(nameof(Sections))]
    public void Given_a_rule_When_rendered_Then_the_page_has_each_part_the_rule_calls_for(RuleBuilder rule, string[] parts)
    {
        string page = RuleDocsRenderer.Render(Parse(rule));

        page.ShouldSatisfyAllConditions([.. parts.Select<string, Action>(part => () => page.ShouldContain(part))]);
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
    public void Given_a_rule_file_path_When_rendered_relative_to_the_repo_Then_the_file_is_shown_relative_with_forward_slashes()
    {
        Rule rule = Parse(A.Rule().WithId("SR0004").InProject().NamedFile("SR0004-no-result.yaml"));

        string page = RuleDocsRenderer.Render(rule, TestPaths.RepoRoot);

        page.ShouldContain("| Rule file | `src/Test/.sagaro/rules/SR0004-no-result.yaml` |");
        page.ShouldContain("set `enabled: false` in `SR0004-no-result.yaml`");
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
