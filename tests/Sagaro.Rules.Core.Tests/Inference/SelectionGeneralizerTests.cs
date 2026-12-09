using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class SelectionGeneralizerTests
{
    [Fact]
    public void Given_a_static_method_call_When_generalized_Then_arguments_become_typed_placeholders_named_after_parameters()
    {
        ContextCode code = ContextCode.Create("bool blank = string.IsNullOrWhiteSpace(customer.Name);");

        GeneralizedPattern pattern = SelectionGeneralizer.Generalize(code.Find<InvocationExpressionSyntax>("string.IsNullOrWhiteSpace(customer.Name)"), code.Model, TestContext.Current.CancellationToken).ShouldNotBeNull();

        pattern.Match.ShouldBe("string.IsNullOrWhiteSpace($value:string$)");
        pattern.Display.ShouldBe("string.IsNullOrWhiteSpace(...)");
    }

    [Fact]
    public void Given_a_static_property_When_generalized_Then_the_type_is_fully_qualified()
    {
        ContextCode code = ContextCode.Create("DateTime now = DateTime.Now;");

        GeneralizedPattern pattern = SelectionGeneralizer.Generalize(code.Find<MemberAccessExpressionSyntax>("DateTime.Now"), code.Model, TestContext.Current.CancellationToken).ShouldNotBeNull();

        pattern.Match.ShouldBe("System.DateTime.Now");
    }

    [Fact]
    public void Given_an_object_creation_When_generalized_Then_the_constructor_is_matched_by_full_type_name()
    {
        ContextCode code = ContextCode.Create("HttpClient client = new HttpClient();");

        GeneralizedPattern pattern = SelectionGeneralizer.Generalize(code.Find<ObjectCreationExpressionSyntax>("new HttpClient()"), code.Model, TestContext.Current.CancellationToken).ShouldNotBeNull();

        pattern.Match.ShouldBe("new System.Net.Http.HttpClient()");
        pattern.Display.ShouldBe("new HttpClient(...)");
    }

    [Fact]
    public void Given_an_instance_method_call_When_generalized_Then_the_receiver_is_a_typed_target_placeholder()
    {
        ContextCode code = ContextCode.Create("customer.Rename(\"x\");");

        GeneralizedPattern pattern = SelectionGeneralizer.Generalize(code.Find<InvocationExpressionSyntax>("customer.Rename(\"x\")"), code.Model, TestContext.Current.CancellationToken).ShouldNotBeNull();

        pattern.Match.ShouldBe("$target:Contoso.Customer$.Rename($name:string$)");
    }

    [Fact]
    public void Given_an_expression_statement_When_generalized_Then_the_pattern_is_a_statement()
    {
        ContextCode code = ContextCode.Create("customer.Rename(\"x\");");

        GeneralizedPattern pattern = SelectionGeneralizer.Generalize(code.Find<ExpressionStatementSyntax>("customer.Rename(\"x\");"), code.Model, TestContext.Current.CancellationToken).ShouldNotBeNull();

        pattern.Match.ShouldBe("$target:Contoso.Customer$.Rename($name:string$);");
    }

    [Fact]
    public void Given_a_local_variable_When_generalized_Then_there_is_no_pattern()
    {
        ContextCode code = ContextCode.Create("int local = 1; int copy = local;");

        GeneralizedPattern? pattern = SelectionGeneralizer.Generalize(code.Find<IdentifierNameSyntax>("local"), code.Model, TestContext.Current.CancellationToken);

        pattern.ShouldBeNull();
    }
}
