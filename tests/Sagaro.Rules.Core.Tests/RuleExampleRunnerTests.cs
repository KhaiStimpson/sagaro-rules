using Sagaro.Rules.Core.Examples;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleExampleRunnerTests
{
    private static RuleBuilder IsBlankRule() => A.Rule()
        .WithId("SR0001")
        .Matching("string.IsNullOrWhiteSpace($value:string$)")
        .ReplacingWith("$value$.IsBlank()")
        .WithUsing(Snippets.IsBlankNamespace);

    private static RuleExampleResult Run(RuleBuilder builder)
    {
        RuleFile file = builder.ToRuleFile();
        Rule rule = RuleParser.Parse(file.Path, file.Text).Rule!;
        return RuleExampleRunner.Run(rule, TestReferences.Framework, [Snippets.IsBlankExtension], TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Given_statement_examples_using_an_undeclared_variable_When_run_Then_they_pass()
    {
        RuleBuilder rule = IsBlankRule().WithExamples(
            bad: "if (string.IsNullOrWhiteSpace(name)) return;",
            good: "if (name.IsBlank()) return;");

        RuleExampleResult result = Run(rule);

        result.Failures.ShouldBeEmpty();
        result.Passed.ShouldBeTrue();
    }

    [Fact]
    public void Given_a_bad_example_the_rule_does_not_flag_When_run_Then_it_fails_saying_no_finding_was_found()
    {
        RuleBuilder rule = IsBlankRule().WithExamples(bad: "string s = \"\"; bool b = string.IsNullOrEmpty(s);", good: null);

        RuleExampleResult result = Run(rule);

        RuleExampleFailure failure = result.Failures.ShouldHaveSingleItem();
        failure.Example.ShouldBe(RuleExampleKind.Bad);
        failure.Reason.ShouldStartWith("The bad example should produce exactly one SR0001 finding, but it produced none.");
    }

    [Fact]
    public void Given_a_bad_example_with_two_matches_When_run_Then_it_fails_with_the_count_and_lines()
    {
        RuleBuilder rule = A.Rule().WithId("SR0002").WithExamples(
            bad: "System.DateTime a = System.DateTime.Now;\nSystem.DateTime b = System.DateTime.Now;",
            good: null);

        RuleExampleResult result = Run(rule);

        result.Failures.ShouldHaveSingleItem().Reason.ShouldStartWith("The bad example should produce exactly one SR0002 finding, but it produced 2 (lines 1 and 2).");
    }

    [Fact]
    public void Given_a_good_example_the_rule_flags_When_run_Then_it_fails_with_the_line()
    {
        RuleBuilder rule = A.Rule().WithId("SR0002").WithExamples(bad: null, good: "System.DateTime a = System.DateTime.UtcNow;\nSystem.DateTime b = System.DateTime.Now;");

        RuleExampleResult result = Run(rule);

        RuleExampleFailure failure = result.Failures.ShouldHaveSingleItem();
        failure.Example.ShouldBe(RuleExampleKind.Good);
        failure.Reason.ShouldBe("The good example should produce no SR0002 findings, but it produced 1 (line 2).");
    }

    [Fact]
    public void Given_a_fix_that_does_not_produce_the_good_example_When_run_Then_it_fails_showing_both()
    {
        RuleBuilder rule = IsBlankRule().WithExamples(
            bad: "if (string.IsNullOrWhiteSpace(name)) return;",
            good: "if (!name.IsBlank()) return;");

        RuleExampleResult result = Run(rule);

        RuleExampleFailure failure = result.Failures.ShouldHaveSingleItem();
        failure.Example.ShouldBe(RuleExampleKind.Fix);
        failure.Reason.ShouldBe("Fixing the bad example doesn't give the good one.\n  fixed: if (name.IsBlank()) return;\n  good:  if (!name.IsBlank()) return;");
    }

    [Fact]
    public void Given_a_fix_that_differs_only_in_whitespace_When_run_Then_it_passes()
    {
        RuleBuilder rule = IsBlankRule().WithExamples(
            bad: "if (string.IsNullOrWhiteSpace(name)) return;",
            good: "if (name.IsBlank())\n    return;");

        RuleExampleResult result = Run(rule);

        result.Passed.ShouldBeTrue();
    }

    [Fact]
    public void Given_member_declaration_examples_When_run_Then_they_are_wrapped_in_a_class_and_pass()
    {
        RuleBuilder rule = A.Rule().WithId("SR0002").WithExamples(
            bad: "public System.DateTime Created() => System.DateTime.Now;",
            good: "public System.DateTime Created() => System.DateTime.UtcNow;");

        RuleExampleResult result = Run(rule);

        result.Failures.ShouldBeEmpty();
    }

    [Fact]
    public void Given_type_declaration_examples_When_run_Then_they_are_used_as_is_and_pass()
    {
        RuleBuilder rule = A.Rule().WithId("SR0003").Matching("new System.Net.Http.HttpClient()").WithExamples(
            bad: "public sealed class Api\n{\n    private readonly System.Net.Http.HttpClient _http = new System.Net.Http.HttpClient();\n}",
            good: "public sealed class Api(System.Net.Http.IHttpClientFactory factory)\n{\n    private readonly System.Net.Http.HttpClient _http = factory.CreateClient();\n}");

        RuleExampleResult result = Run(rule);

        result.Failures.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_bad_example_that_does_not_compile_When_it_produces_no_finding_Then_the_reason_includes_the_compiler_error()
    {
        RuleBuilder rule = A.Rule().WithId("SR0002").WithExamples(bad: "System.DateTime a = System.DateTime.Now() ;", good: null);

        RuleExampleResult result = Run(rule);

        result.Failures.ShouldHaveSingleItem().Reason.ShouldContain("It doesn't compile, which may be why: CS");
    }

    [Fact]
    public void Given_a_rule_without_examples_When_run_Then_it_is_skipped()
    {
        RuleExampleResult result = Run(A.Rule());

        result.Skipped.ShouldBeTrue();
        result.SkipReason.ShouldBe("SR0001 has no examples.");
        result.Passed.ShouldBeFalse();
    }

    [Fact]
    public void Given_a_rule_whose_pattern_is_invalid_When_run_Then_it_fails_with_the_rule_problem()
    {
        RuleExampleResult result = Run(A.Rule().Matching("System.DateTime.Now +").WithExamples(bad: "_ = 1;", good: null));

        result.Failures.ShouldHaveSingleItem().Reason.ShouldStartWith("The rule itself can't run: 'match' isn't valid C#");
    }

    private static RuleExampleResult RunWith(RuleBuilder builder, params Microsoft.CodeAnalysis.MetadataReference[] references)
    {
        RuleFile file = builder.ToRuleFile();
        Rule rule = RuleParser.Parse(file.Path, file.Text).Rule!;
        return RuleExampleRunner.Run(rule, [.. TestReferences.Framework, .. references], [], TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Given_a_statement_rule_with_examples_When_run_Then_they_pass()
    {
        RuleBuilder rule = A.Rule().WithId("SR0004")
            .Matching("if ($x$ == null) throw new System.ArgumentNullException(nameof($x$));")
            .ReplacingWith("System.ArgumentNullException.ThrowIfNull($x$);")
            .WithExamples(
                bad: "object? order = null;\nif (order == null) throw new ArgumentNullException(nameof(order));",
                good: "object? order = null;\nSystem.ArgumentNullException.ThrowIfNull(order);");

        RuleExampleResult result = Run(rule);

        result.Failures.ShouldBeEmpty();
    }

    [Fact]
    public void Given_an_attribute_rule_with_examples_When_run_Then_they_pass()
    {
        RuleBuilder rule = A.Rule().WithId("SR0005")
            .Matching("[System.Obsolete()]")
            .ReplacingWith("[System.Obsolete(\"Use the v2 API\")]")
            .WithExamples(
                bad: "[Obsolete]\npublic void Send() { }",
                good: "[System.Obsolete(\"Use the v2 API\")]\npublic void Send() { }");

        RuleExampleResult result = Run(rule);

        result.Failures.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_require_rule_with_examples_When_run_Then_they_pass()
    {
        RuleBuilder rule = A.Rule().WithId("SR0010")
            .Requiring("class", "Microsoft.AspNetCore.Authorization.AuthorizeAttribute", "Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute")
            .DerivingFrom("Microsoft.AspNetCore.Mvc.ControllerBase")
            .WithExamples(
                bad: "public class OrdersController : Microsoft.AspNetCore.Mvc.ControllerBase { }",
                good: "[Microsoft.AspNetCore.Authorization.Authorize]\npublic class OrdersController : Microsoft.AspNetCore.Mvc.ControllerBase { }");

        RuleExampleResult result = RunWith(rule, TestAssemblies.AspNetCore);

        result.Skipped.ShouldBeFalse();
        result.Failures.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_require_rule_whose_good_example_misses_the_attribute_When_run_Then_the_good_example_fails()
    {
        RuleBuilder rule = A.Rule().WithId("SR0010")
            .Requiring("class", "Microsoft.AspNetCore.Authorization.AuthorizeAttribute")
            .DerivingFrom("Microsoft.AspNetCore.Mvc.ControllerBase")
            .WithExamples(bad: null, good: "public class OrdersController : Microsoft.AspNetCore.Mvc.ControllerBase { }");

        RuleExampleResult result = RunWith(rule, TestAssemblies.AspNetCore);

        result.Failures.ShouldHaveSingleItem().Example.ShouldBe(RuleExampleKind.Good);
    }

    [Fact]
    public void Given_a_forbid_rule_with_examples_When_run_Then_they_pass()
    {
        RuleBuilder rule = A.Rule().WithId("SR0011")
            .Forbidding("Microsoft.EntityFrameworkCore")
            .InProjects("Contoso.Domain")
            .WithExamples(
                bad: "public class OrdersDb : Microsoft.EntityFrameworkCore.DbContext { }",
                good: "public class OrdersDb { }");

        RuleExampleResult result = RunWith(rule, TestAssemblies.EntityFrameworkCore);

        result.Skipped.ShouldBeFalse();
        result.Failures.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("bool M(System.Collections.Generic.List<int> b) => b.Count() > 0;")]
    [InlineData("bool HasBookings(System.Collections.Generic.List<int> b) => b.Count() > 0;")]
    [InlineData("bool M(System.Collections.Generic.List<int> bookings) => bookings.Count() > 0;")]
    [InlineData("bool M(System.Collections.Generic.List<int> source) => source.Count() > 0;")]
    public void Given_a_method_shaped_replace_example_When_run_Then_fixing_bad_gives_good(string bad)
    {
        RuleBuilder rule = A.Rule().WithId("SR0006")
            .Matching("$source$.Count() > 0")
            .ReplacingWith("$source$.Any()")
            .WithUsing("System.Linq")
            .WithExamples(bad: bad, good: bad.Replace("Count() > 0", "Any()", StringComparison.Ordinal));

        RuleExampleResult result = RunWith(rule);

        result.Failures.ShouldBeEmpty();
    }
}
