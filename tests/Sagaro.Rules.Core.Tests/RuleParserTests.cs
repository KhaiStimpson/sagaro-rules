using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleParserTests
{
    private const string Path = TestPaths.RepoRules + "SR0001-rule.yaml";

    private static RuleParseResult Parse(string yaml) => RuleParser.Parse(Path, yaml);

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
    public void Given_the_full_v1_example_from_the_spec_When_parsed_Then_every_section_is_read()
    {
        string yaml = """
            id: SR0001                     # required, SR0001–SR4999
            title: Use IsBlank() instead of string.IsNullOrWhiteSpace   # defaults to the id
            severity: warning              # error | warning | info | hidden (default warning)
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
        rule.Title.ShouldBe("Use IsBlank() instead of string.IsNullOrWhiteSpace");
        rule.HelpUrl.ShouldBe("https://example.com/SR0001");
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

    [Fact]
    public void Given_a_hash_inside_quotes_When_parsed_Then_it_is_kept_and_a_trailing_comment_is_dropped()
    {
        string yaml = "id: SR0001\nmatch: \"System.DateTime.Now\" # a comment\nmessage: \"Use C# time\"\n";

        RuleParseResult result = Parse(yaml);

        result.Rule.ShouldNotBeNull().Match.ShouldBe("System.DateTime.Now");
        result.Rule.Message.ShouldBe("Use C# time");
    }

    [Fact]
    public void Given_a_plain_title_with_an_apostrophe_and_a_comment_When_parsed_Then_the_comment_is_dropped()
    {
        string yaml = "id: SR0001\ntitle: Don't use DateTime.Now # why: tests\nmatch: System.DateTime.Now\n";

        RuleParseResult result = Parse(yaml);

        result.Rule.ShouldNotBeNull().Title.ShouldBe("Don't use DateTime.Now");
    }

    [Fact]
    public void Given_double_quoted_escapes_When_parsed_Then_they_are_unescaped()
    {
        string yaml = "id: SR0001\nmatch: System.DateTime.Now\nmessage: \"Say \\\"no\\\" to C:\\\\temp\"\n";

        RuleParseResult result = Parse(yaml);

        result.Rule.ShouldNotBeNull().Message.ShouldBe("Say \"no\" to C:\\temp");
    }

    [Fact]
    public void Given_a_strip_block_scalar_When_parsed_Then_it_has_no_final_newline()
    {
        string yaml = "id: SR0001\nmatch: |-\n  System.DateTime.Now\n";

        RuleParseResult result = Parse(yaml);

        result.Rule.ShouldNotBeNull().Match.ShouldBe("System.DateTime.Now");
    }

    [Fact]
    public void Given_a_block_scalar_with_nested_indentation_and_blank_lines_When_parsed_Then_relative_indentation_is_kept()
    {
        string yaml = "id: SR0001\nmatch: System.DateTime.Now\nexamples:\n  bad: |\n    if (x)\n    {\n\n        y();\n    }\n\n  good: |\n    z();\n";

        RuleParseResult result = Parse(yaml);

        result.Rule.ShouldNotBeNull().Examples.ShouldNotBeNull().Bad.ShouldBe("if (x)\n{\n\n    y();\n}\n");
    }

    [Fact]
    public void Given_an_unknown_severity_When_parsed_Then_it_is_an_error_listing_the_valid_ones()
    {
        RuleFile file = A.Rule().WithSeverity("loud").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Errors.ShouldHaveSingleItem().Message.ShouldBe("Unknown severity 'loud'. Use error, warning, info or hidden.");
    }

    [Fact]
    public void Given_a_file_without_an_id_When_parsed_Then_there_is_no_rule_and_an_error_saying_how_to_add_one()
    {
        RuleParseResult result = Parse("match: System.DateTime.Now\n");

        result.Rule.ShouldBeNull();
        result.Errors.ShouldHaveSingleItem().Message.ShouldContain("Add a line like 'id: SR0001'");
    }

    [Fact]
    public void Given_an_unknown_key_When_parsed_Then_it_is_a_warning_and_the_rule_still_loads()
    {
        RuleFile file = A.Rule().WithLine("colour: red").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        RuleLoadError warning = result.Errors.ShouldHaveSingleItem();
        warning.IsWarning.ShouldBeTrue();
        warning.Message.ShouldStartWith("Unknown key 'colour' is ignored; the rule still loads.");
        result.HasFatalErrors.ShouldBeFalse();
    }

    [Fact]
    public void Given_a_misspelt_key_When_parsed_Then_the_warning_suggests_the_right_one()
    {
        RuleFile file = A.Rule().WithLine("helpurl: https://wiki/SR0001").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Errors.ShouldHaveSingleItem().Message.ShouldEndWith("Did you mean 'helpUrl'?");
    }

    [Fact]
    public void Given_an_unknown_key_in_a_section_When_parsed_Then_the_warning_names_the_section()
    {
        RuleParseResult result = Parse("id: SR0001\nmatch: System.DateTime.Now\nscope:\n  includes: [\"src/**\"]\n");

        result.Errors.ShouldHaveSingleItem().Message.ShouldContain("Unknown key 'scope.includes'");
    }

    [Fact]
    public void Given_an_unknown_key_When_parsed_Then_the_problem_points_at_its_line()
    {
        RuleParseResult result = Parse("id: SR0001\nmatch: System.DateTime.Now\ncolour: red\n");

        result.Errors.ShouldHaveSingleItem().Line.ShouldBe(3);
    }

    [Fact]
    public void Given_a_rule_with_neither_match_require_nor_forbid_When_parsed_Then_it_says_to_add_one()
    {
        RuleParseResult result = Parse("id: SR0001\ntitle: Nothing\n");

        result.Errors.ShouldHaveSingleItem().Message.ShouldBe("This rule has nothing to check. Add one of 'match' (a C# pattern), 'require' or 'forbid'.");
    }

    [Fact]
    public void Given_a_disabled_rule_with_nothing_to_check_When_parsed_Then_it_is_valid()
    {
        RuleParseResult result = Parse("id: SR0001\nenabled: false\n");

        result.Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_rule_with_both_match_and_forbid_When_parsed_Then_it_says_a_rule_checks_one_thing()
    {
        RuleFile file = A.Rule().WithLine("forbid:\n  namespaces: [System.Data]").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Errors.ShouldHaveSingleItem().Message.ShouldStartWith("This rule has both 'match' and 'forbid', but a rule checks one thing.");
    }

    [Fact]
    public void Given_enabled_that_is_not_a_boolean_When_parsed_Then_it_is_an_error()
    {
        RuleFile file = A.Rule().WithLine("enabled: maybe").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Errors.ShouldHaveSingleItem().Message.ShouldBe("'enabled' must be true or false, not 'maybe'.");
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

    [Fact]
    public void Given_a_require_rule_on_something_other_than_class_or_method_When_parsed_Then_it_is_an_error()
    {
        RuleFile file = A.Rule().Requiring("struct", "System.ObsoleteAttribute").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Errors.ShouldHaveSingleItem().Message.ShouldBe("'require.on' must be class or method, not 'struct'.");
    }

    [Fact]
    public void Given_a_forbid_rule_without_namespaces_When_parsed_Then_it_is_an_error()
    {
        RuleParseResult result = Parse("id: SR0001\nforbid:\n  namespaces: []\n");

        result.Errors.ShouldHaveSingleItem().Message.ShouldStartWith("'forbid' needs at least one namespace");
    }

    [Fact]
    public void Given_a_relative_help_url_When_parsed_Then_it_is_a_warning_and_dropped()
    {
        RuleFile file = A.Rule().WithHelpUrl("wiki/SR0001").ToRuleFile();

        RuleParseResult result = RuleParser.Parse(file.Path, file.Text);

        result.Errors.ShouldHaveSingleItem().IsWarning.ShouldBeTrue();
        result.Rule.ShouldNotBeNull().HelpUrl.ShouldBeNull();
    }

    [Fact]
    public void Given_an_unclosed_quote_When_parsed_Then_it_is_an_error_on_that_line()
    {
        RuleParseResult result = Parse("id: SR0001\nmatch: \"System.DateTime.Now\n");

        RuleLoadError error = result.Errors.ShouldHaveSingleItem();
        error.Message.ShouldStartWith("Line 2 has a quote that isn't closed.");
        error.Line.ShouldBe(2);
    }

    [Fact]
    public void Given_a_line_indented_with_a_tab_When_parsed_Then_it_says_to_use_spaces()
    {
        RuleParseResult result = Parse("id: SR0001\nmatch: System.DateTime.Now\nusings:\n\t- System\n");

        result.Errors.ShouldContain(e => e.Message.Contains("indented with a tab", StringComparison.Ordinal));
    }

    [Fact]
    public void Given_a_plain_value_containing_a_colon_and_space_When_parsed_Then_it_says_to_quote_it()
    {
        RuleParseResult result = Parse("id: SR0001\nmatch: System.DateTime.Now\ntitle: Rule: no Now\n");

        result.Errors.ShouldHaveSingleItem().Message.ShouldContain("must be quoted");
    }

    [Fact]
    public void Given_the_same_key_twice_When_parsed_Then_it_is_an_error()
    {
        RuleParseResult result = Parse("id: SR0001\nmatch: System.DateTime.Now\nmatch: System.DateTime.UtcNow\n");

        result.Errors.ShouldHaveSingleItem().Message.ShouldBe("Key 'match' appears twice. Keep one of them.");
    }

    [Fact]
    public void Given_a_third_level_of_nesting_When_parsed_Then_it_says_one_level_is_allowed()
    {
        RuleParseResult result = Parse("id: SR0001\nmatch: System.DateTime.Now\nscope:\n  include:\n    deeper:\n      x: y\n");

        result.Errors.ShouldContain(e => e.Message.Contains("one level of nesting", StringComparison.Ordinal));
    }
}
