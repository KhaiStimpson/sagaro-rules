using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

/// <summary>Built-in placeholders a <c>forbid</c> or <c>require</c> rule's own message can use, so it keeps what was found.</summary>
public sealed class MessagePlaceholderTests
{
    private const string Authorize = "Microsoft.AspNetCore.Authorization.AuthorizeAttribute";
    private const string AllowAnonymous = "Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute";

    private static Task<ImmutableArray<Diagnostic>> ForbidAsync(string message) => new TestHost()
        .WithAssemblyName("Contoso.Domain")
        .WithReference(TestAssemblies.EntityFrameworkCore)
        .WithRule(A.Rule().WithId("SR0011").Forbidding("Microsoft.EntityFrameworkCore").WithMessage(message))
        .WithSource("Code.cs", "public class OrdersDb : Microsoft.EntityFrameworkCore.DbContext { }")
        .DiagnosticsAsync(new SagaroRulesAnalyzer());

    private static Task<ImmutableArray<Diagnostic>> RequireAsync(string message) => new TestHost()
        .WithReference(TestAssemblies.AspNetCore)
        .WithRule(A.Rule().WithId("SR0010").Requiring("class", Authorize, AllowAnonymous).DerivingFrom("Microsoft.AspNetCore.Mvc.ControllerBase").WithMessage(message))
        .WithSource("Code.cs", "public class OrdersController : Microsoft.AspNetCore.Mvc.ControllerBase { }")
        .DiagnosticsAsync(new SagaroRulesAnalyzer());

    [Fact]
    public async Task Given_a_forbid_message_with_symbol_and_namespace_When_a_type_leaks_Then_both_are_filled()
    {
        ImmutableArray<Diagnostic> diagnostics = await ForbidAsync("$symbol$ is from $namespace$; keep persistence in Infrastructure");

        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture)
            .ShouldBe("DbContext is from Microsoft.EntityFrameworkCore; keep persistence in Infrastructure (SR0011, SR0011-rule.yaml)");
    }

    [Fact]
    public async Task Given_a_require_message_with_target_and_attributes_When_a_controller_has_neither_Then_both_are_filled()
    {
        ImmutableArray<Diagnostic> diagnostics = await RequireAsync("$target$ needs $attributes$");

        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture)
            .ShouldBe("OrdersController needs [Authorize] or [AllowAnonymous] (SR0010, SR0010-rule.yaml)");
    }

    [Fact]
    public async Task Given_a_require_message_using_a_forbid_placeholder_When_the_analyzer_runs_Then_the_invalid_rule_names_the_valid_ones()
    {
        ImmutableArray<Diagnostic> diagnostics = await RequireAsync("$symbol$ needs an attribute");

        Diagnostic diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("SR9999");
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            "SR0010-rule.yaml: 'message' uses $symbol$, which a require rule doesn't have. A require rule's message can use $target$ and $attributes$.");
    }
}
