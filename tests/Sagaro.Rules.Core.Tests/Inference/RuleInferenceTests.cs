using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class RuleInferenceTests
{
    [Theory]
    [InlineData("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", "string.IsNullOrWhiteSpace($name$)", "$name$.IsBlank()")]
    [InlineData("new HttpClient()", "httpClientFactory.CreateClient()", "new HttpClient()", "httpClientFactory.CreateClient()")]
    [InlineData("x.Count() > 0", "x.Any()", "$x$.Count() > 0", "$x$.Any()")]
    // Arguments that swap places.
    [InlineData("Foo(a, b)", "Bar(b, a)", "Foo($a$, $b$)", "Bar($b$, $a$)")]
    // The largest shared expression is the placeholder, unless after also uses a part of it.
    [InlineData("Check(order.Customer.Name)", "Validate(order.Customer.Name)", "Check($name$)", "Validate($name$)")]
    [InlineData("F(a.B)", "G(a.B, a)", "F($a$.B)", "G($a$.B, $a$)")]
    // Constants stay literal, whether they are the edit or not.
    [InlineData("Wait(100)", "Wait(200)", "Wait(100)", "Wait(200)")]
    [InlineData("Round(total, 2)", "Math.Round(total, 2)", "Round($total$, 2)", "Math.Round($total$, 2)")]
    // Parentheses aren't doubled.
    [InlineData("Check(a ?? b)", "(a ?? b).IsValid()", "Check($x$)", "$x$.IsValid()")]
    // The same expression twice has to be equal.
    [InlineData("Math.Max(a, a)", "a", "Math.Max($a$, $a$)", "$a$")]
    // A type name in both isn't a placeholder.
    [InlineData("Console.WriteLine(message)", "Console.Out.WriteLine(message)", "Console.WriteLine($message$)", "Console.Out.WriteLine($message$)")]
    [InlineData("if (x == null) throw new ArgumentNullException(nameof(x));", "ArgumentNullException.ThrowIfNull(x);", "if ($x$ == null) throw new ArgumentNullException(nameof($x$));", "ArgumentNullException.ThrowIfNull($x$);", SnippetKind.Statement)]
    public void Given_a_rewrite_When_inferred_Then_the_shared_code_becomes_placeholders_and_the_rule_round_trips(string before, string after, string match, string replace, SnippetKind kind = SnippetKind.Expression)
    {
        InferenceResult result = RuleInference.Infer(before, after);

        result.Status.ShouldBe(InferenceStatus.Success);
        result.Kind.ShouldBe(kind);
        result.Match.ShouldBe(match);
        result.Replace.ShouldBe(replace);
        (result.Draft!.Match, result.Draft.Replace).ShouldBe((match, replace));
        result.ShouldRoundTrip(before, after);
        result.ShouldCompile();
    }

    [Fact]
    public void Given_several_statements_When_inferred_Then_a_multi_statement_rule_is_produced()
    {
        InferenceResult result = RuleInference.Infer("var t = Load();\nSave(t);", "Save(Load());");

        result.Kind.ShouldBe(SnippetKind.Statements);
        result.Match.ShouldBe("var t = $load$;\nSave(t);");
        result.Replace.ShouldBe("Save($load$);");
    }

    [Theory]
    [InlineData("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", "Use $name$.IsBlank() instead of string.IsNullOrWhiteSpace")]
    [InlineData("new HttpClient()", "httpClientFactory.CreateClient()", "Use httpClientFactory.CreateClient() instead of new HttpClient()")]
    public void Given_a_rewrite_When_inferred_Then_the_draft_has_a_plain_english_title_and_message(string before, string after, string title)
    {
        InferenceResult result = RuleInference.Infer(before, after);

        result.Draft!.Title.ShouldBe(title);
        result.Draft.Message.ShouldBe(title);
    }

    [Fact]
    public void Given_a_call_rewritten_to_a_wrapper_When_inferred_Then_the_binding_explains_which_spans_became_the_placeholder()
    {
        InferenceResult result = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()");

        InferredBinding binding = result.Bindings.ShouldHaveSingleItem();
        binding.Placeholder.ShouldBe("name");
        binding.Code.ShouldBe("customer.Name");
        binding.BeforeSpans.ShouldBe([new TextSpan(26, 13)]);
        binding.AfterSpans.ShouldBe([new TextSpan(0, 13)]);
    }

    [Fact]
    public void Given_a_static_property_replaced_by_unrelated_code_When_inferred_Then_the_replacement_is_literal()
    {
        InferenceResult result = RuleInference.Infer("DateTime.Now", "clock.Now");

        result.Match.ShouldBe("DateTime.Now");
        result.Replace.ShouldBe("clock.Now");
        result.Bindings.ShouldBeEmpty();
        result.Notes.ShouldNotBeEmpty();
    }

    [Fact]
    public void Given_the_same_expression_twice_in_before_When_inferred_Then_the_alternatives_are_returned()
    {
        InferenceResult result = RuleInference.Infer("Math.Max(a, a)", "a");

        InferenceAmbiguity ambiguity = result.Ambiguities.ShouldHaveSingleItem();
        ambiguity.Placeholder.ShouldBe("a");
        ambiguity.BeforeSpans.ShouldBe([new TextSpan(9, 1), new TextSpan(12, 1)]);
        ambiguity.Alternatives.Select(a => a.Match).ShouldBe(["Math.Max($a$, $a$)", "Math.Max($a$, $a2$)", "Math.Max($a2$, $a$)"]);
    }

    [Theory]
    [InlineData("Foo(a)", "Foo( a )", InferenceStatus.NoChange, "Before and after are the same code, so there is nothing to make a rule from.")]
    [InlineData("Foo(a,", "Bar(a)", InferenceStatus.Invalid, "The before code is not valid C#: Invalid expression term '}'")]
    [InlineData("Foo(a)", "if (a) Bar();", InferenceStatus.Invalid, "The before and after code must both be expressions or both be statements.")]
    public void Given_a_rewrite_that_cannot_be_a_rule_When_inferred_Then_the_result_says_why(string before, string after, InferenceStatus status, string error)
    {
        InferenceResult result = RuleInference.Infer(before, after);

        result.Status.ShouldBe(status);
        result.Draft.ShouldBeNull();
        result.Error.ShouldBe(error);
    }

    [Fact]
    public void Given_two_rules_that_differ_only_in_names_When_inferred_Then_their_canonical_forms_are_equal()
    {
        InferenceResult first = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()");
        InferenceResult second = RuleInference.Infer("string.IsNullOrWhiteSpace( order.Title )", "order.Title.IsBlank()");

        (second.CanonicalMatch, second.CanonicalReplace).ShouldBe((first.CanonicalMatch, first.CanonicalReplace));
    }
}
