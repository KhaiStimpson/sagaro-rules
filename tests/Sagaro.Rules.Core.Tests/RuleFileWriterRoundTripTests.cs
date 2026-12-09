using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleFileWriterRoundTripTests
{
    private const string Path = TestPaths.RepoRules + "SR0005-rule.yaml";

    private static Rule RoundTrip(Rule rule)
    {
        RuleParseResult parsed = RuleParser.Parse(Path, RuleFileWriter.Render(rule));
        parsed.Errors.ShouldBeEmpty();
        return parsed.Rule.ShouldNotBeNull();
    }

    [Fact]
    public void Given_a_match_rule_with_every_v1_field_When_rendered_and_parsed_Then_it_is_the_same_rule()
    {
        Rule rule = new()
        {
            Id = "SR0005",
            Title = "Use \"IsBlank\" (C:\\ paths too)",
            Severity = "error",
            Message = "Use $value$.IsBlank()",
            HelpUrl = "https://wiki.contoso.com/SR0005",
            Match = "string.IsNullOrWhiteSpace($value:string$)",
            Replace = "$value$.IsBlank()",
            Examples = new RuleExamples
            {
                Bad = "if (string.IsNullOrWhiteSpace(name))\n{\n    return;\n}\n",
                Good = "if (name.IsBlank()) return;",
            },
            Scope = new RuleScope(),
        };
        rule.Usings.Add("Contoso.Extensions");
        rule.Scope.Include.Add("src/**");
        rule.Scope.Exclude.Add("**/Generated/**");
        rule.Scope.Projects.Add("Contoso.Domain*");

        Rule parsed = RoundTrip(rule);

        parsed.Id.ShouldBe(rule.Id);
        parsed.Title.ShouldBe(rule.Title);
        parsed.Severity.ShouldBe(rule.Severity);
        parsed.Message.ShouldBe(rule.Message);
        parsed.HelpUrl.ShouldBe(rule.HelpUrl);
        parsed.Match.ShouldBe(rule.Match);
        parsed.Replace.ShouldBe(rule.Replace);
        parsed.Usings.ShouldBe(rule.Usings);
        parsed.Examples.ShouldNotBeNull().Bad.ShouldBe(rule.Examples.Bad);
        parsed.Examples.Good.ShouldBe(rule.Examples.Good);
        parsed.Scope.ShouldNotBeNull().Include.ShouldBe(rule.Scope.Include);
        parsed.Scope.Exclude.ShouldBe(rule.Scope.Exclude);
        parsed.Scope.Projects.ShouldBe(rule.Scope.Projects);
    }

    [Fact]
    public void Given_a_disabled_rule_When_rendered_and_parsed_Then_it_is_still_disabled()
    {
        Rule rule = new() { Id = "SR0005", Title = "Off", Match = "System.DateTime.Now", Enabled = false };

        Rule parsed = RoundTrip(rule);

        parsed.Enabled.ShouldBeFalse();
    }

    [Fact]
    public void Given_a_require_rule_When_rendered_and_parsed_Then_it_is_the_same_rule()
    {
        Rule rule = new()
        {
            Id = "SR0006",
            Title = "Controllers need [Authorize]",
            Require = new RequireSpec { On = "class", DerivesFrom = "Microsoft.AspNetCore.Mvc.ControllerBase", WithAttribute = "Microsoft.AspNetCore.Mvc.ApiControllerAttribute" },
        };
        rule.Require.AnyAttribute.Add("Microsoft.AspNetCore.Authorization.AuthorizeAttribute");
        rule.Require.AnyAttribute.Add("Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute");

        Rule parsed = RoundTrip(rule);

        RequireSpec require = parsed.Require.ShouldNotBeNull();
        require.On.ShouldBe("class");
        require.DerivesFrom.ShouldBe(rule.Require.DerivesFrom);
        require.WithAttribute.ShouldBe(rule.Require.WithAttribute);
        require.AnyAttribute.ShouldBe(rule.Require.AnyAttribute);
    }

    [Fact]
    public void Given_a_forbid_rule_When_rendered_and_parsed_Then_it_is_the_same_rule()
    {
        Rule rule = new() { Id = "SR0007", Title = "Domain stays persistence-free", Forbid = new ForbidSpec() };
        rule.Forbid.Namespaces.Add("Microsoft.EntityFrameworkCore");

        Rule parsed = RoundTrip(rule);

        parsed.Forbid.ShouldNotBeNull().Namespaces.ShouldBe(["Microsoft.EntityFrameworkCore"]);
    }
}
