using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class RuleInferenceWithContextTests
{
    private static readonly InferenceContext Context = ContextCode.Create().Context;

    /// <summary>Before, after, match, replace, title, usings.</summary>
    public static TheoryData<string, string, string, string, string, string[]> Rewrites() => new()
    {
        {
            "string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()",
            "string.IsNullOrWhiteSpace($value:string$)", "$value$.IsBlank()",
            "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace", ["Contoso.Extensions"]
        },
        {
            "DateTime.Now", "clock.Now",
            "System.DateTime.Now", "clock.Now",
            "Use clock.Now instead of DateTime.Now", []
        },
        {
            "new HttpClient()", "httpClientFactory.CreateClient()",
            "new System.Net.Http.HttpClient()", "httpClientFactory.CreateClient()",
            "Use httpClientFactory.CreateClient() instead of new HttpClient()", []
        },
        {
            "items.Count() > 0", "items.Any()",
            "$source$.Count() > 0", "$source$.Any()",
            "Use $source$.Any() instead of $source$.Count() > 0", ["System.Linq"]
        },
        {
            "if (x == null) throw new ArgumentNullException(nameof(x));", "ArgumentNullException.ThrowIfNull(x);",
            "if ($argument$ == null) throw new System.ArgumentNullException(nameof($argument$));", "ArgumentNullException.ThrowIfNull($argument$);",
            "Use ArgumentNullException.ThrowIfNull($argument$) instead of if ($argument$ == null) throw new ArgumentNullException(n...", ["System"]
        },
        {
            "Api.Foo(a, b)", "Api.Bar(b, a)",
            "Contoso.Api.Foo($first:int$, $second:int$)", "Api.Bar($second$, $first$)",
            "Use Api.Bar($second$, $first$) instead of Api.Foo", ["Contoso"]
        },
        {
            "Vet.Treat(pet)", "Vet.Heal(pet)",
            "Contoso.Vet.Treat($animal:Contoso.Animal$)", "Vet.Heal($animal$)",
            "Use Vet.Heal($animal$) instead of Vet.Treat", ["Contoso"]
        },
    };

    [Theory]
    [MemberData(nameof(Rewrites))]
    public void Given_a_rewrite_When_inferred_with_context_Then_placeholders_are_named_and_typed_after_parameters_and_types_are_qualified(
        string before, string after, string match, string replace, string title, string[] usings)
    {
        InferenceResult result = RuleInference.Infer(before, after, Context);

        result.Match.ShouldBe(match);
        result.Replace.ShouldBe(replace);
        result.Draft!.Title.ShouldBe(title);
        result.Draft.Usings.ShouldBe(usings);
        result.ShouldReproduceAfter(after);
        result.ShouldCompile();
    }

    [Fact]
    public void Given_a_null_check_When_inferred_with_context_Then_the_repeated_argument_is_reported_as_ambiguous()
    {
        InferenceResult result = RuleInference.Infer("if (x == null) throw new ArgumentNullException(nameof(x));", "ArgumentNullException.ThrowIfNull(x);", Context);

        result.Ambiguities.ShouldHaveSingleItem().BeforeSpans.Count.ShouldBe(2);
    }

    [Fact]
    public void Given_a_context_position_outside_a_method_body_When_inferred_Then_it_falls_back_to_syntax_only()
    {
        InferenceContext outside = new(Context.Model, 0);

        InferenceResult result = RuleInference.Infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", outside);

        result.Match.ShouldBe("string.IsNullOrWhiteSpace($name$)");
    }
}
