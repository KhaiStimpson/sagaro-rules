using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Inference;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class RuleInferenceWithContextTests
{
    private static readonly InferenceContext Context = ContextCode.Create().Context;

    [Fact]
    public void Given_a_call_rewritten_to_a_wrapper_When_inferred_with_context_Then_the_placeholder_is_named_and_typed_after_the_parameter()
    {
        InferenceResult result = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", Context);

        result.Match.ShouldBe("string.IsNullOrWhiteSpace($value:string$)");
        result.Replace.ShouldBe("$value$.IsBlank()");
    }

    [Fact]
    public void Given_a_call_rewritten_to_a_wrapper_When_inferred_with_context_Then_the_wrapper_namespace_is_a_using()
    {
        InferenceResult result = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", Context);

        result.Draft!.Usings.ShouldBe(["Contoso.Extensions"]);
    }

    [Fact]
    public void Given_a_call_rewritten_to_a_wrapper_When_inferred_with_context_Then_the_title_names_the_replacement()
    {
        InferenceResult result = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", Context);

        result.Draft!.Title.ShouldBe("Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace");
    }

    [Fact]
    public void Given_an_inferred_wrapper_rule_When_matched_against_real_code_Then_the_fix_reproduces_the_after_code()
    {
        ContextCode code = ContextCode.Create("bool blank = string.IsNullOrWhiteSpace(customer.Name);");
        InferenceResult result = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", code.Context);
        CompiledPattern pattern = CompiledPattern.Compile(new Rule { Id = "SR0001", Match = result.Match! }).Pattern.ShouldNotBeNull();

        MatchResult match = Matcher.TryMatch(pattern, code.Find<InvocationExpressionSyntax>("string.IsNullOrWhiteSpace(customer.Name)"), code.Model, CancellationToken.None).ShouldNotBeNull();

        Matcher.Fill(result.Replace!, match).ShouldBe("customer.Name.IsBlank()");
    }

    [Fact]
    public void Given_a_static_property_When_inferred_with_context_Then_the_type_is_fully_qualified_in_match_only()
    {
        InferenceResult result = RuleInference.Infer("DateTime.Now", "clock.Now", Context);

        result.Match.ShouldBe("System.DateTime.Now");
        result.Replace.ShouldBe("clock.Now");
        result.Draft!.Title.ShouldBe("Use clock.Now instead of DateTime.Now");
    }

    [Fact]
    public void Given_an_inferred_static_property_rule_When_matched_against_real_code_Then_it_matches()
    {
        ContextCode code = ContextCode.Create("System.DateTime now = DateTime.Now;");
        InferenceResult result = RuleInference.Infer("DateTime.Now", "clock.Now", code.Context);
        CompiledPattern pattern = CompiledPattern.Compile(new Rule { Id = "SR0001", Match = result.Match! }).Pattern.ShouldNotBeNull();

        MatchResult? match = Matcher.TryMatch(pattern, code.Find<MemberAccessExpressionSyntax>("DateTime.Now"), code.Model, CancellationToken.None);

        match.ShouldNotBeNull();
    }

    [Fact]
    public void Given_an_object_creation_When_inferred_with_context_Then_the_created_type_is_fully_qualified()
    {
        InferenceResult result = RuleInference.Infer("new HttpClient()", "httpClientFactory.CreateClient()", Context);

        result.Match.ShouldBe("new System.Net.Http.HttpClient()");
        result.Replace.ShouldBe("httpClientFactory.CreateClient()");
        result.ShouldCompile();
    }

    [Fact]
    public void Given_a_count_comparison_When_inferred_with_context_Then_the_receiver_is_named_after_the_extension_parameter()
    {
        InferenceResult result = RuleInference.Infer("items.Count() > 0", "items.Any()", Context);

        result.Match.ShouldBe("$source$.Count() > 0");
        result.Replace.ShouldBe("$source$.Any()");
        result.Draft!.Usings.ShouldBe(["System.Linq"]);
    }

    [Fact]
    public void Given_a_null_check_When_inferred_with_context_Then_the_placeholder_is_named_after_the_after_parameter()
    {
        const string After = "ArgumentNullException.ThrowIfNull(x);";

        InferenceResult result = RuleInference.Infer("if (x == null) throw new ArgumentNullException(nameof(x));", After, Context);

        result.Match.ShouldBe("if ($argument$ == null) throw new System.ArgumentNullException(nameof($argument$));");
        result.Replace.ShouldBe("ArgumentNullException.ThrowIfNull($argument$);");
        result.Draft!.Usings.ShouldBe(["System"]);
        result.ShouldReproduceAfter(After);
    }

    [Fact]
    public void Given_a_null_check_When_inferred_with_context_Then_the_repeated_argument_is_reported_as_ambiguous()
    {
        InferenceResult result = RuleInference.Infer("if (x == null) throw new ArgumentNullException(nameof(x));", "ArgumentNullException.ThrowIfNull(x);", Context);

        result.Ambiguities.ShouldHaveSingleItem().BeforeSpans.Count.ShouldBe(2);
    }

    [Fact]
    public void Given_arguments_that_swap_places_When_inferred_with_context_Then_placeholders_are_typed_parameters()
    {
        const string After = "Api.Bar(b, a)";

        InferenceResult result = RuleInference.Infer("Api.Foo(a, b)", After, Context);

        result.Match.ShouldBe("Contoso.Api.Foo($first:int$, $second:int$)");
        result.Replace.ShouldBe("Api.Bar($second$, $first$)");
        result.ShouldReproduceAfter(After);
    }

    [Fact]
    public void Given_an_argument_of_a_class_that_is_not_sealed_When_inferred_with_context_Then_the_placeholder_is_typed_after_the_parameter()
    {
        const string After = "Vet.Heal(pet)";

        InferenceResult result = RuleInference.Infer("Vet.Treat(pet)", After, Context);

        result.Match.ShouldBe("Contoso.Vet.Treat($animal:Contoso.Animal$)");
        result.ShouldReproduceAfter(After);
    }

    [Fact]
    public void Given_a_context_position_outside_a_method_body_When_inferred_Then_it_falls_back_to_syntax_only()
    {
        InferenceContext outside = new(Context.Model, 0);

        InferenceResult result = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", outside);

        result.Match.ShouldBe("string.IsNullOrWhiteSpace($name$)");
    }
}
