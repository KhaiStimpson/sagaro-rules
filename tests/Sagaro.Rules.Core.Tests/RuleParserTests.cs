using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleParserTests
{
    private const string Path = TestPaths.RepoRules + "SR0001-rule.yaml";

    private static RuleParseResult Parse(string yaml) => RuleParser.Parse(Path, yaml);

    [Fact]
    public void Given_the_full_v1_example_from_the_spec_When_parsed_Then_every_section_is_read()
    {
        string yaml = """
            id: SR0001                     # required, SR0001–SR4999
            title: Use IsBlank() instead of string.IsNullOrWhiteSpace   # defaults to the id
            severity: error                # error | warning | info | hidden (default warning)
            message: "Use $value$.IsBlank()"   # optional
            enabled: true
            helpUrl: https://example.com/SR0001  # optional

            match: "string.IsNullOrWhiteSpace($value:string$)"
            replace: "$value$.IsBlank()"
            usings:
              - Contoso.Orders.Extensions

            examples:
              bad: |
                if (string.IsNullOrWhiteSpace(name)) return;
              good: |
                if (name.IsBlank()) return;

            scope:
              include: ["src/**"]
              exclude: ["**/Generated/**", "**/*.Designer.cs"]
              projects: ["Contoso.Domain*"]
            """;

        RuleParseResult result = Parse(yaml);

        result.Errors.ShouldBeEmpty();
        Rule rule = result.Rule.ShouldNotBeNull();
        rule.Id.ShouldBe("SR0001");
        rule.Title.ShouldBe("Use IsBlank() instead of string.IsNullOrWhiteSpace");
        rule.DiagnosticSeverity.ShouldBe(DiagnosticSeverity.Error);
        rule.Message.ShouldBe("Use $value$.IsBlank()");
        rule.HelpUrl.ShouldBe("https://example.com/SR0001");
        rule.Match.ShouldBe("string.IsNullOrWhiteSpace($value:string$)");
        rule.Replace.ShouldBe("$value$.IsBlank()");
        rule.Usings.ShouldBe(["Contoso.Orders.Extensions"]);
        rule.Examples.ShouldNotBeNull().Bad.ShouldBe("if (string.IsNullOrWhiteSpace(name)) return;\n");
        rule.Examples.Good.ShouldBe("if (name.IsBlank()) return;\n");
        rule.Scope.ShouldNotBeNull().Include.ShouldBe(["src/**"]);
        rule.Scope.Exclude.ShouldBe(["**/Generated/**", "**/*.Designer.cs"]);
        rule.Scope.Projects.ShouldBe(["Contoso.Domain*"]);
    }

    [Fact]
    public void Given_a_require_rule_When_parsed_Then_the_require_section_is_read()
    {
        string yaml = """
            id: SR0010
            require:
              on: class
              derivesFrom: Microsoft.AspNetCore.Mvc.ControllerBase
              withAttribute: Microsoft.AspNetCore.Mvc.ApiControllerAttribute
              anyAttribute:
                - Microsoft.AspNetCore.Authorization.AuthorizeAttribute
                - Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute
            """;

        RuleParseResult result = Parse(yaml);

        result.Errors.ShouldBeEmpty();
        Rule rule = result.Rule.ShouldNotBeNull();
        rule.Kind.ShouldBe(RuleKind.Require);
        RequireSpec require = rule.Require.ShouldNotBeNull();
        require.On.ShouldBe("class");
        require.DerivesFrom.ShouldBe("Microsoft.AspNetCore.Mvc.ControllerBase");
        require.WithAttribute.ShouldBe("Microsoft.AspNetCore.Mvc.ApiControllerAttribute");
        require.AnyAttribute.ShouldBe(["Microsoft.AspNetCore.Authorization.AuthorizeAttribute", "Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute"]);
    }

    [Fact]
    public void Given_a_forbid_rule_with_a_flow_list_When_parsed_Then_the_namespaces_are_read()
    {
        string yaml = "id: SR0011\nforbid:\n  namespaces: [Microsoft.EntityFrameworkCore, 'System.Data']\n";

        RuleParseResult result = Parse(yaml);

        result.Errors.ShouldBeEmpty();
        result.Rule.ShouldNotBeNull().Kind.ShouldBe(RuleKind.Forbid);
        result.Rule.Forbid.ShouldNotBeNull().Namespaces.ShouldBe(["Microsoft.EntityFrameworkCore", "System.Data"]);
    }

    [Fact]
    public void Given_a_rule_without_a_title_When_parsed_Then_the_id_is_the_title()
    {
        RuleFile file = A.Rule().WithId("SR0007").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Rule.ShouldNotBeNull().Title.ShouldBe("SR0007");
    }

    [Theory]
    [InlineData("\"System.DateTime.Now\" # a comment", "System.DateTime.Now")]
    [InlineData("\"Use C# time\"", "Use C# time")]
    [InlineData("Don't use DateTime.Now # why: tests", "Don't use DateTime.Now")]
    [InlineData("\"Say \\\"no\\\" to C:\\\\temp\"", "Say \"no\" to C:\\temp")]
    [InlineData("|-\n  System.DateTime.Now", "System.DateTime.Now")]
    public void Given_a_quoted_commented_or_block_value_When_parsed_Then_only_the_text_is_kept(string value, string expected)
    {
        RuleParseResult result = Parse($"id: SR0001\nmatch: System.DateTime.Now\ntitle: {value}\n");

        result.Errors.ShouldBeEmpty();
        result.Rule.ShouldNotBeNull().Title.ShouldBe(expected);
    }

    [Fact]
    public void Given_a_block_scalar_with_nested_indentation_and_blank_lines_When_parsed_Then_relative_indentation_is_kept()
    {
        string yaml = "id: SR0001\nmatch: System.DateTime.Now\nexamples:\n  bad: |\n    if (x)\n    {\n\n        y();\n    }\n\n  good: |\n    z();\n";

        RuleParseResult result = Parse(yaml);

        result.Rule.ShouldNotBeNull().Examples.ShouldNotBeNull().Bad.ShouldBe("if (x)\n{\n\n    y();\n}\n");
    }

    [Fact]
    public void Given_a_file_without_an_id_When_parsed_Then_there_is_no_rule_and_an_error_saying_how_to_add_one()
    {
        RuleParseResult result = Parse("match: System.DateTime.Now\n");

        result.Rule.ShouldBeNull();
        result.Errors.ShouldHaveSingleItem().Message.ShouldContain("Add a line like 'id: SR0001'");
    }

    [Theory]
    [InlineData("match: System.DateTime.Now\nseverity: loud", 3, "Unknown severity 'loud'. Use error, warning, info or hidden.")]
    [InlineData("match: System.DateTime.Now\nenabled: maybe", 3, "'enabled' must be true or false, not 'maybe'.")]
    [InlineData("title: Nothing", 1, "This rule has nothing to check. Add one of 'match' (a C# pattern), 'require' or 'forbid'. (To switch an inherited rule on, the file has only its 'id' and 'enabled: true'.)")]
    [InlineData("enabled: true\nseverity: error", 1, "This rule has nothing to check. Add one of 'match' (a C# pattern), 'require' or 'forbid'. (To switch an inherited rule on, the file has only its 'id' and 'enabled: true'.)")]
    [InlineData("match: System.DateTime.Now\nforbid:\n  namespaces: [System.Data]", 3, "This rule has both 'match' and 'forbid', but a rule checks one thing. Keep one of them and move the other into its own rule file.")]
    [InlineData("require:\n  on: struct\n  anyAttribute: [System.ObsoleteAttribute]", 3, "'require.on' must be class or method, not 'struct'.")]
    [InlineData("forbid:\n  namespaces: []", 2, "'forbid' needs at least one namespace under 'namespaces', e.g. namespaces: [Microsoft.EntityFrameworkCore].")]
    [InlineData("match: \"System.DateTime.Now", 2, "Line 2 has a quote that isn't closed. Close it on the same line, or use a | block for text over several lines.")]
    [InlineData("match: System.DateTime.Now\ntitle: Rule: no Now", 3, "Line 3: a value that contains ': ' must be quoted. Put the value in double quotes.")]
    [InlineData("match: System.DateTime.Now\nmatch: System.DateTime.UtcNow", 3, "Key 'match' appears twice. Keep one of them.")]
    [InlineData("match: System.DateTime.Now\nusings:\n\t- System", 4, "Line 4 is indented with a tab. YAML only allows spaces; indent with two spaces.")]
    [InlineData("match: System.DateTime.Now\nscope:\n  include:\n    deeper:\n      x: y", 5, "Line 5 nests a third level. Rule files allow one level of nesting (e.g. scope: then include:).")]
    public void Given_an_invalid_rule_When_parsed_Then_the_error_says_what_to_change_and_where(string yaml, int line, string message)
    {
        RuleParseResult result = Parse($"id: SR0001\n{yaml}\n");

        RuleLoadError error = result.Errors.ShouldHaveSingleItem();
        error.Message.ShouldBe(message);
        error.Line.ShouldBe(line);
        error.IsWarning.ShouldBeFalse();
    }

    [Theory]
    [InlineData("colour: red", 3, "Unknown key 'colour' is ignored; the rule still loads. Known keys: id, title, severity, message, enabled, helpUrl, match, replace, usings, examples, scope, require, forbid.")]
    [InlineData("helpurl: https://wiki/SR0001", 3, "Unknown key 'helpurl' is ignored; the rule still loads. Did you mean 'helpUrl'?")]
    [InlineData("scope:\n  includes: [\"src/**\"]", 4, "Unknown key 'scope.includes' is ignored; the rule still loads. Did you mean 'scope.include'?")]
    [InlineData("helpUrl: wiki/SR0001", 3, "'helpUrl' must be an absolute http(s) link, e.g. https://wiki.contoso.com/SR0001. The default help link is used instead.")]
    public void Given_a_harmless_mistake_When_parsed_Then_it_is_a_warning_and_the_rule_still_loads(string yaml, int line, string message)
    {
        RuleParseResult result = Parse($"id: SR0001\nmatch: System.DateTime.Now\n{yaml}\n");

        RuleLoadError warning = result.Errors.ShouldHaveSingleItem();
        warning.Message.ShouldBe(message);
        warning.Line.ShouldBe(line);
        warning.IsWarning.ShouldBeTrue();
        result.HasFatalErrors.ShouldBeFalse();
        result.Rule.ShouldNotBeNull().HelpUrl.ShouldBeNull();
    }

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public void Given_a_file_that_only_switches_a_rule_on_or_off_When_parsed_Then_it_is_valid(string enabled)
    {
        RuleParseResult result = Parse($"id: SR0001\nenabled: {enabled}\n");

        result.Errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/src/**", "it is an absolute path")]
    [InlineData("src/[ab]/**", "[ ], { } and ! aren't supported")]
    [InlineData("src/**x/*.cs", "** must be a whole folder name")]
    [InlineData("../other/**", "it goes up a folder")]
    public void Given_a_bad_glob_When_parsed_Then_it_says_why_and_how_globs_work(string glob, string why)
    {
        RuleFile file = A.Rule().Including(glob).ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        string message = result.Errors.ShouldHaveSingleItem().Message;
        message.ShouldContain($"The glob '{glob}' in 'scope.include' can't be used: {why}");
        message.ShouldContain("relative to the folder that holds .sagaro/");
    }
}
