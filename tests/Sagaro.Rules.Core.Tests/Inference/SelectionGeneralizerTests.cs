using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class SelectionGeneralizerTests
{
    /// <summary>Generalizes <paramref name="selection"/>, code inside the method body <paramref name="body"/>.</summary>
    private static GeneralizedPattern? Generalize(string body, string selection)
    {
        ContextCode code = ContextCode.Create(body);
        return SelectionGeneralizer.Generalize(code.Find<SyntaxNode>(selection), code.Model, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("bool blank = string.IsNullOrWhiteSpace(customer.Name);", "string.IsNullOrWhiteSpace(customer.Name)", "string.IsNullOrWhiteSpace($value:string$)", "string.IsNullOrWhiteSpace(...)")]
    [InlineData("DateTime now = DateTime.Now;", "DateTime.Now", "System.DateTime.Now", "System.DateTime.Now")]
    [InlineData("HttpClient client = new HttpClient();", "new HttpClient()", "new System.Net.Http.HttpClient()", "new HttpClient(...)")]
    [InlineData("customer.Rename(\"x\");", "customer.Rename(\"x\")", "$target:Contoso.Customer$.Rename($name:string$)", "Customer.Rename(...)")]
    [InlineData("customer.Rename(\"x\");", "customer.Rename(\"x\");", "$target:Contoso.Customer$.Rename($name:string$);", "Customer.Rename(...)")]
    [InlineData("if (x == null) throw new ArgumentNullException(nameof(x));", "if (x == null) throw new ArgumentNullException(nameof(x));", "if ($x$ == null) throw new System.ArgumentNullException(nameof($x$));", "if (x == null) throw new ArgumentNullException(nameof(x));")]
    [InlineData("if (customer.Name == null) return;", "if (customer.Name == null) return;", "if ($name$ == null) return;", "if (customer.Name == null) return;")]
    [InlineData("[Obsolete(\"old\")] void Local() { }", "Obsolete(\"old\")", "[System.Obsolete]", "[Obsolete]")]
    public void Given_selected_code_When_generalized_Then_values_become_placeholders_and_types_are_qualified(string body, string selection, string match, string display)
    {
        GeneralizedPattern pattern = Generalize(body, selection).ShouldNotBeNull();

        pattern.Match.ShouldBe(match);
        pattern.Display.ShouldBe(display);
    }

    [Fact]
    public void Given_a_local_variable_When_generalized_Then_there_is_no_pattern() =>
        Generalize("int local = 1; int copy = local;", "local").ShouldBeNull();
}
