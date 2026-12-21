using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class RequireRuleTests
{
    private const string Authorize = "Microsoft.AspNetCore.Authorization.AuthorizeAttribute";
    private const string AllowAnonymous = "Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute";

    private static RuleBuilder ControllersNeedAuth() => A.Rule()
        .WithId("SR0010")
        .Requiring("class", Authorize, AllowAnonymous)
        .DerivingFrom("Microsoft.AspNetCore.Mvc.ControllerBase");

    private static TestHost Host(RuleBuilder rule, string code) => new TestHost()
        .WithReference(TestAssemblies.AspNetCore)
        .WithRule(rule)
        .WithSource("Code.cs", "using Microsoft.AspNetCore.Mvc;\nusing Microsoft.AspNetCore.Authorization;\n" + code);

    private static Task<ImmutableArray<Diagnostic>> DiagnoseAsync(RuleBuilder rule, string code) => Host(rule, code).DiagnosticsAsync(new SagaroRulesAnalyzer());

    [Fact]
    public async Task Given_a_controller_rule_When_a_controller_has_neither_attribute_Then_it_is_reported_on_its_name_saying_what_is_missing()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(ControllersNeedAuth(), "public class OrdersController : ControllerBase { }");

        TestHost.ReportedCode(diagnostics).ShouldBe(["OrdersController"]);
        diagnostics[0].GetMessage(CultureInfo.InvariantCulture).ShouldBe("OrdersController has neither [Authorize] nor [AllowAnonymous]. Add one (SR0010, SR0010-rule.yaml)");
    }

    [Theory]
    [InlineData("[Authorize] public class OrdersController : ControllerBase { }")]
    [InlineData("[AllowAnonymous] public class OrdersController : ControllerBase { }")]
    [InlineData("[Authorize(\"admin\")] public class OrdersController : ControllerBase { }")]
    [InlineData("public sealed class AdminAttribute : AuthorizeAttribute { } [Admin] public class OrdersController : ControllerBase { }")]
    [InlineData("[Authorize] public abstract class SecureController : Controller { } public class OrdersController : SecureController { }")]
    [InlineData("public abstract class BaseController : ControllerBase { }")]
    [InlineData("public class OrderService { }")]
    public async Task Given_a_controller_rule_When_a_class_has_or_inherits_an_attribute_or_is_not_a_concrete_controller_Then_it_is_not_reported(string code)
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(ControllersNeedAuth(), code);

        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public abstract class CrudController<T> : ControllerBase { } public class OrdersController : CrudController<int> { }")]
    [InlineData("public partial class OrdersController : ControllerBase { } public partial class OrdersController { }")]
    public async Task Given_a_controller_rule_When_a_controller_has_a_generic_base_or_two_parts_Then_it_is_reported_once(string code)
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(ControllersNeedAuth(), code);

        TestHost.ReportedCode(diagnostics).ShouldBe(["OrdersController"]);
    }

    [Fact]
    public async Task Given_a_class_rule_with_a_with_attribute_filter_When_a_class_lacks_the_filter_attribute_Then_it_is_not_checked()
    {
        RuleBuilder rule = A.Rule().WithId("SR0010").Requiring("class", Authorize).WithAttributeFilter("Microsoft.AspNetCore.Mvc.ApiControllerAttribute");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class Plain { } [ApiController] public class Api { }");

        TestHost.ReportedCode(diagnostics).ShouldBe(["Api"]);
    }

    [Fact]
    public async Task Given_a_method_rule_When_an_action_has_no_attribute_Then_it_is_reported_with_a_single_attribute_message()
    {
        RuleBuilder rule = A.Rule().WithId("SR0011").Requiring("method", Authorize).DerivingFrom("Microsoft.AspNetCore.Mvc.ControllerBase");

        Diagnostic diagnostic = (await DiagnoseAsync(rule, "public class OrdersController : ControllerBase { public void Get() { } private void Helper() { } }")).ShouldHaveSingleItem();

        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldStartWith("Get doesn't have [Authorize]. Add it (SR0011");
    }

    [Fact]
    public async Task Given_a_method_rule_When_the_controller_has_the_attribute_Then_its_actions_are_not_reported()
    {
        RuleBuilder rule = A.Rule().WithId("SR0011").Requiring("method", Authorize, AllowAnonymous).DerivingFrom("Microsoft.AspNetCore.Mvc.ControllerBase");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "[Authorize] public class OrdersController : ControllerBase { public void Get() { } }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_require_rule_When_a_class_is_reported_Then_a_fix_is_offered_for_each_attribute()
    {
        TestHost host = Host(ControllersNeedAuth(), "public class OrdersController : ControllerBase { }");

        IReadOnlyList<string> titles = await host.FixTitlesAsync("Code.cs");

        titles.ShouldBe(["Add [Authorize] (SR0010)", "Add [AllowAnonymous] (SR0010)"]);
    }

    [Fact]
    public async Task Given_a_require_rule_When_the_add_fix_is_applied_Then_the_attribute_and_its_using_are_added()
    {
        TestHost host = new TestHost()
            .WithReference(TestAssemblies.AspNetCore)
            .WithRule(ControllersNeedAuth())
            .WithSource("Code.cs", "using Microsoft.AspNetCore.Mvc;\n\npublic class OrdersController : ControllerBase\n{\n}\n");

        string fixedCode = await host.ApplyFixAsync("Code.cs", "Add [Authorize] (SR0010)");

        fixedCode.ShouldBe("using Microsoft.AspNetCore.Authorization;\nusing Microsoft.AspNetCore.Mvc;\n\n[Authorize]\npublic class OrdersController : ControllerBase\n{\n}\n");
    }
}
