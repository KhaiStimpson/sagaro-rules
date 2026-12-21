using Sagaro.Rules.Core.Examples;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleExampleRunnerTests
{
    private const string Controller = "public class OrdersController : Microsoft.AspNetCore.Mvc.ControllerBase { }";

    private static RuleBuilder IsBlankRule() => A.Rule()
        .Matching("string.IsNullOrWhiteSpace($value:string$)")
        .ReplacingWith("$value$.IsBlank()")
        .WithUsing(Snippets.IsBlankNamespace);

    private static RuleBuilder AnyRule() => A.Rule().Matching("$source$.Count() > 0").ReplacingWith("$source$.Any()").WithUsing("System.Linq");

    private static RuleBuilder ControllerRule(params string[] anyAttribute) => A.Rule()
        .Requiring("class", anyAttribute)
        .DerivingFrom("Microsoft.AspNetCore.Mvc.ControllerBase");

    private static RuleExampleResult Run(RuleBuilder builder)
    {
        RuleFile file = builder.ToRuleFile();
        Rule rule = RuleParser.Parse(file.Path, file.Text).Rule!;
        return RuleExampleRunner.Run(
            rule,
            [.. TestReferences.Framework, TestAssemblies.AspNetCore, TestAssemblies.EntityFrameworkCore],
            [Snippets.IsBlankExtension],
            TestContext.Current.CancellationToken);
    }

    public static TheoryData<string, RuleBuilder> PassingRules() => new()
    {
        {
            "statements using an undeclared variable",
            IsBlankRule().WithExamples("if (string.IsNullOrWhiteSpace(name)) return;", "if (name.IsBlank()) return;")
        },
        {
            "good differs from the fix only in whitespace",
            IsBlankRule().WithExamples("if (string.IsNullOrWhiteSpace(name)) return;", "if (name.IsBlank())\n    return;")
        },
        {
            "member declarations",
            A.Rule().WithExamples("public System.DateTime Created() => System.DateTime.Now;", "public System.DateTime Created() => System.DateTime.UtcNow;")
        },
        {
            "type declarations",
            A.Rule().Matching("new System.Net.Http.HttpClient()").WithExamples(
                "public sealed class Api\n{\n    private readonly System.Net.Http.HttpClient _http = new System.Net.Http.HttpClient();\n}",
                "public sealed class Api(System.Net.Http.IHttpClientFactory factory)\n{\n    private readonly System.Net.Http.HttpClient _http = factory.CreateClient();\n}")
        },
        {
            "statement rule",
            A.Rule()
                .Matching("if ($x$ == null) throw new System.ArgumentNullException(nameof($x$));")
                .ReplacingWith("System.ArgumentNullException.ThrowIfNull($x$);")
                .WithExamples(
                    "object? order = null;\nif (order == null) throw new ArgumentNullException(nameof(order));",
                    "object? order = null;\nSystem.ArgumentNullException.ThrowIfNull(order);")
        },
        {
            "attribute rule",
            A.Rule()
                .Matching("[System.Obsolete()]")
                .ReplacingWith("[System.Obsolete(\"Use the v2 API\")]")
                .WithExamples("[Obsolete]\npublic void Send() { }", "[System.Obsolete(\"Use the v2 API\")]\npublic void Send() { }")
        },
        {
            "require rule",
            ControllerRule("Microsoft.AspNetCore.Authorization.AuthorizeAttribute", "Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute")
                .WithExamples(Controller, "[Microsoft.AspNetCore.Authorization.Authorize]\n" + Controller)
        },
        {
            "forbid rule",
            A.Rule()
                .Forbidding("Microsoft.EntityFrameworkCore")
                .InProjects("Contoso.Domain")
                .WithExamples("public class OrdersDb : Microsoft.EntityFrameworkCore.DbContext { }", "public class OrdersDb { }")
        },
        {
            "method called M, parameter b",
            AnyRule().WithExamples("bool M(System.Collections.Generic.List<int> b) => b.Count() > 0;", "bool M(System.Collections.Generic.List<int> b) => b.Any();")
        },
        {
            "method with a real name",
            AnyRule().WithExamples("bool HasBookings(System.Collections.Generic.List<int> b) => b.Count() > 0;", "bool HasBookings(System.Collections.Generic.List<int> b) => b.Any();")
        },
        {
            "parameter with a real name",
            AnyRule().WithExamples("bool M(System.Collections.Generic.List<int> bookings) => bookings.Count() > 0;", "bool M(System.Collections.Generic.List<int> bookings) => bookings.Any();")
        },
        {
            "parameter named like the placeholder",
            AnyRule().WithExamples("bool M(System.Collections.Generic.List<int> source) => source.Count() > 0;", "bool M(System.Collections.Generic.List<int> source) => source.Any();")
        },
    };

    [Theory]
    [MemberData(nameof(PassingRules))]
    public void Given_examples_that_show_the_rule_When_run_Then_they_pass(string what, RuleBuilder rule)
    {
        RuleExampleResult result = Run(rule);

        result.Failures.ShouldBeEmpty(what);
        result.Passed.ShouldBeTrue(what);
    }

    public static TheoryData<string, RuleBuilder, RuleExampleKind, string> FailingRules() => new()
    {
        {
            "bad isn't flagged",
            IsBlankRule().WithExamples(bad: "string s = \"\"; bool b = string.IsNullOrEmpty(s);", good: null),
            RuleExampleKind.Bad,
            "The bad example should produce exactly one SR0001 finding, but it produced none."
        },
        {
            "bad is flagged twice",
            A.Rule().WithExamples(bad: "System.DateTime a = System.DateTime.Now;\nSystem.DateTime b = System.DateTime.Now;", good: null),
            RuleExampleKind.Bad,
            "The bad example should produce exactly one SR0001 finding, but it produced 2 (lines 1 and 2)."
        },
        {
            "bad doesn't compile",
            A.Rule().WithExamples(bad: "System.DateTime a = System.DateTime.Now() ;", good: null),
            RuleExampleKind.Bad,
            "The bad example should produce exactly one SR0001 finding, but it produced none. It doesn't compile, which may be why: CS1955 Non-invocable member 'DateTime.Now' cannot be used like a method. (line 1)."
        },
        {
            "good is flagged",
            A.Rule().WithExamples(bad: null, good: "System.DateTime a = System.DateTime.UtcNow;\nSystem.DateTime b = System.DateTime.Now;"),
            RuleExampleKind.Good,
            "The good example should produce no SR0001 findings, but it produced 1 (line 2)."
        },
        {
            "good misses the required attribute",
            ControllerRule("Microsoft.AspNetCore.Authorization.AuthorizeAttribute").WithExamples(bad: null, good: Controller),
            RuleExampleKind.Good,
            "The good example should produce no SR0001 findings, but it produced 1 (line 1)."
        },
        {
            "the fix doesn't give good",
            IsBlankRule().WithExamples("if (string.IsNullOrWhiteSpace(name)) return;", "if (!name.IsBlank()) return;"),
            RuleExampleKind.Fix,
            "Fixing the bad example doesn't give the good one.\n  fixed: if (name.IsBlank()) return;\n  good:  if (!name.IsBlank()) return;"
        },
        {
            "the rule itself is broken",
            A.Rule().Matching("System.DateTime.Now +").WithExamples(bad: "_ = 1;", good: null),
            RuleExampleKind.Rule,
            "The rule itself can't run: 'match' isn't valid C#: Expected expression (column 22). Write it as code you could paste into a method, with $name$ placeholders, e.g. string.IsNullOrWhiteSpace($value:string$)."
        },
    };

    [Theory]
    [MemberData(nameof(FailingRules))]
    public void Given_an_example_that_does_not_hold_When_run_Then_it_fails_saying_why(string what, RuleBuilder rule, RuleExampleKind example, string reason)
    {
        RuleExampleResult result = Run(rule);

        RuleExampleFailure failure = result.Failures.ShouldHaveSingleItem(what);
        failure.Example.ShouldBe(example);
        failure.Reason.ShouldBe(reason);
        result.Passed.ShouldBeFalse();
    }

    [Fact]
    public void Given_a_rule_without_examples_When_run_Then_it_is_skipped()
    {
        RuleExampleResult result = Run(A.Rule());

        result.Skipped.ShouldBeTrue();
        result.SkipReason.ShouldBe("SR0001 has no examples.");
        result.Passed.ShouldBeFalse();
    }
}
