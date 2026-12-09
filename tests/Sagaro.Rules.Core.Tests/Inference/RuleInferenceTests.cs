using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class RuleInferenceTests
{
    [Fact]
    public void Given_a_call_rewritten_to_a_wrapper_When_inferred_Then_the_shared_argument_becomes_a_placeholder()
    {
        InferenceResult result = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()");

        result.Status.ShouldBe(InferenceStatus.Success);
        result.Match.ShouldBe("string.IsNullOrWhiteSpace($name$)");
        result.Replace.ShouldBe("$name$.IsBlank()");
    }

    [Fact]
    public void Given_a_call_rewritten_to_a_wrapper_When_inferred_Then_the_rule_round_trips()
    {
        const string Before = "string.IsNullOrWhiteSpace(customer.Name)";
        const string After = "customer.Name.IsBlank()";

        InferenceResult result = RuleInference.Infer(Before, After);

        result.ShouldRoundTrip(Before, After);
        result.ShouldCompile();
    }

    [Fact]
    public void Given_a_call_rewritten_to_a_wrapper_When_inferred_Then_the_draft_has_a_plain_english_title()
    {
        InferenceResult result = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()");

        RuleDraftShape(result).ShouldBe(("Use $name$.IsBlank() instead of string.IsNullOrWhiteSpace", "string.IsNullOrWhiteSpace($name$)", "$name$.IsBlank()"));
        result.Draft!.Message.ShouldBe("Use $name$.IsBlank() instead of string.IsNullOrWhiteSpace");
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
    public void Given_an_object_creation_replaced_by_a_factory_call_When_inferred_Then_the_rule_is_literal_on_both_sides()
    {
        InferenceResult result = RuleInference.Infer("new HttpClient()", "httpClientFactory.CreateClient()");

        result.Match.ShouldBe("new HttpClient()");
        result.Replace.ShouldBe("httpClientFactory.CreateClient()");
        result.Draft!.Title.ShouldBe("Use httpClientFactory.CreateClient() instead of new HttpClient()");
        result.ShouldCompile();
    }

    [Fact]
    public void Given_a_count_comparison_rewritten_to_any_When_inferred_Then_the_receiver_is_the_placeholder_and_the_constant_stays()
    {
        const string Before = "x.Count() > 0";
        const string After = "x.Any()";

        InferenceResult result = RuleInference.Infer(Before, After);

        result.Match.ShouldBe("$x$.Count() > 0");
        result.Replace.ShouldBe("$x$.Any()");
        result.ShouldRoundTrip(Before, After);
    }

    [Fact]
    public void Given_a_null_check_statement_rewritten_to_throw_if_null_When_inferred_Then_a_statement_rule_is_produced()
    {
        const string Before = "if (x == null) throw new ArgumentNullException(nameof(x));";
        const string After = "ArgumentNullException.ThrowIfNull(x);";

        InferenceResult result = RuleInference.Infer(Before, After);

        result.Kind.ShouldBe(SnippetKind.Statement);
        result.Match.ShouldBe("if ($x$ == null) throw new ArgumentNullException(nameof($x$));");
        result.Replace.ShouldBe("ArgumentNullException.ThrowIfNull($x$);");
        result.ShouldRoundTrip(Before, After);
    }

    [Fact]
    public void Given_arguments_that_swap_places_When_inferred_Then_each_argument_is_its_own_placeholder()
    {
        const string Before = "Foo(a, b)";
        const string After = "Bar(b, a)";

        InferenceResult result = RuleInference.Infer(Before, After);

        result.Match.ShouldBe("Foo($a$, $b$)");
        result.Replace.ShouldBe("Bar($b$, $a$)");
        result.ShouldRoundTrip(Before, After);
    }

    [Fact]
    public void Given_a_nested_shared_expression_When_inferred_Then_the_largest_shared_expression_is_the_placeholder()
    {
        InferenceResult result = RuleInference.Infer("Check(order.Customer.Name)", "Validate(order.Customer.Name)");

        result.Bindings.ShouldHaveSingleItem().Code.ShouldBe("order.Customer.Name");
        result.Match.ShouldBe("Check($name$)");
    }

    [Fact]
    public void Given_after_also_uses_part_of_a_shared_expression_When_inferred_Then_the_part_becomes_the_placeholder()
    {
        const string Before = "F(a.B)";
        const string After = "G(a.B, a)";

        InferenceResult result = RuleInference.Infer(Before, After);

        result.Match.ShouldBe("F($a$.B)");
        result.Replace.ShouldBe("G($a$.B, $a$)");
        result.ShouldRoundTrip(Before, After);
    }

    [Fact]
    public void Given_constants_that_differ_When_inferred_Then_they_are_the_edit()
    {
        InferenceResult result = RuleInference.Infer("Wait(100)", "Wait(200)");

        result.Match.ShouldBe("Wait(100)");
        result.Replace.ShouldBe("Wait(200)");
    }

    [Fact]
    public void Given_a_constant_in_both_When_inferred_Then_it_stays_literal()
    {
        const string Before = "Round(total, 2)";
        const string After = "Math.Round(total, 2)";

        InferenceResult result = RuleInference.Infer(Before, After);

        result.Match.ShouldBe("Round($total$, 2)");
        result.Replace.ShouldBe("Math.Round($total$, 2)");
    }

    [Fact]
    public void Given_a_shared_expression_that_needs_parentheses_When_inferred_Then_the_replacement_does_not_double_them()
    {
        const string Before = "Check(a ?? b)";
        const string After = "(a ?? b).IsValid()";

        InferenceResult result = RuleInference.Infer(Before, After);

        result.Replace.ShouldBe("$x$.IsValid()");
        result.ShouldRoundTrip(Before, After);
    }

    [Fact]
    public void Given_the_same_expression_twice_in_before_When_inferred_Then_the_primary_rule_requires_them_to_be_equal()
    {
        InferenceResult result = RuleInference.Infer("Math.Max(a, a)", "a");

        result.Match.ShouldBe("Math.Max($a$, $a$)");
        result.Replace.ShouldBe("$a$");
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

    [Fact]
    public void Given_several_statements_When_inferred_Then_a_multi_statement_rule_is_produced()
    {
        InferenceResult result = RuleInference.Infer("var t = Load();\nSave(t);", "Save(Load());");

        result.Kind.ShouldBe(SnippetKind.Statements);
        result.Match.ShouldBe("var t = $load$;\nSave(t);");
        result.Replace.ShouldBe("Save($load$);");
    }

    [Fact]
    public void Given_identical_before_and_after_When_inferred_Then_the_result_says_nothing_changed()
    {
        InferenceResult result = RuleInference.Infer("Foo(a)", "Foo( a )");

        result.Status.ShouldBe(InferenceStatus.NoChange);
        result.Draft.ShouldBeNull();
        result.Error.ShouldNotBeNull();
    }

    [Fact]
    public void Given_before_code_that_does_not_parse_When_inferred_Then_the_result_is_an_error_not_an_exception()
    {
        InferenceResult result = RuleInference.Infer("Foo(a,", "Bar(a)");

        result.Status.ShouldBe(InferenceStatus.Invalid);
        result.Error.ShouldNotBeNull().ShouldContain("before");
    }

    [Fact]
    public void Given_an_expression_before_and_a_statement_after_When_inferred_Then_the_result_is_an_error()
    {
        InferenceResult result = RuleInference.Infer("Foo(a)", "if (a) Bar();");

        result.Status.ShouldBe(InferenceStatus.Invalid);
    }

    [Fact]
    public void Given_a_type_name_in_both_When_inferred_without_context_Then_it_is_not_a_placeholder()
    {
        InferenceResult result = RuleInference.Infer("Console.WriteLine(message)", "Console.Out.WriteLine(message)");

        result.Match.ShouldBe("Console.WriteLine($message$)");
        result.Replace.ShouldBe("Console.Out.WriteLine($message$)");
    }

    [Fact]
    public void Given_two_rules_that_differ_only_in_names_When_inferred_Then_their_canonical_forms_are_equal()
    {
        InferenceResult first = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()");
        InferenceResult second = RuleInference.Infer("string.IsNullOrWhiteSpace( order.Title )", "order.Title.IsBlank()");

        (second.CanonicalMatch, second.CanonicalReplace).ShouldBe((first.CanonicalMatch, first.CanonicalReplace));
    }

    private static (string Title, string Match, string? Replace) RuleDraftShape(InferenceResult result) =>
        (result.Draft!.Title, result.Draft.Match, result.Draft.Replace);
}
