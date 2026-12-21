using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class AttributePatternTests
{
    [Theory]
    [InlineData("using System; public class C { [Obsolete] public void M() { } }")]
    [InlineData("using System; public class C { [ObsoleteAttribute] public void M() { } }")]
    [InlineData("public class C { [System.Obsolete(\"old\")] public void M() { } }")]
    [InlineData("using Old = System.ObsoleteAttribute; public class C { [Old] public void M() { } }")]
    [InlineData("using System; using System.Diagnostics.CodeAnalysis; public class C { [ExcludeFromCodeCoverage, Obsolete] public void M() { } }")]
    public async Task Given_an_attribute_pattern_When_code_uses_the_attribute_in_any_spelling_Then_it_is_reported(string code)
    {
        RuleBuilder rule = A.Rule().Matching("[System.Obsolete]");

        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(rule, code);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe("SR0001");
    }

    [Fact]
    public async Task Given_an_attribute_pattern_When_code_uses_a_lookalike_attribute_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("[System.Obsolete]");

        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(rule, """
            public sealed class ObsoleteAttribute : System.Attribute { }
            public class C { [Obsolete] public void M() { } }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_attribute_pattern_with_a_placeholder_When_code_passes_an_argument_Then_the_message_shows_it()
    {
        RuleBuilder rule = A.Rule().Matching("[System.Obsolete($message$)]").WithMessage("Obsolete: $message$");

        Diagnostic diagnostic = (await TestHost.DiagnoseAsync(rule, "public class C { [System.Obsolete(\"use N\")] public void M() { } }")).ShouldHaveSingleItem();

        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldStartWith("Obsolete: \"use N\"");
    }

    [Fact]
    public async Task Given_an_attribute_pattern_with_an_empty_argument_list_When_code_passes_arguments_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("[System.Obsolete()]");

        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(rule, "public class C { [System.Obsolete(\"use N\")] public void M() { } [System.Obsolete] public void N() { } }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("[System.Obsolete()]", "[System.Obsolete(\"Use the v2 API\")]", "[Obsolete]", "[System.Obsolete(\"Use the v2 API\")]")]
    [InlineData("[System.Obsolete($message$)]", "[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]",
        "[ExcludeFromCodeCoverage, Obsolete(\"x\")]", "[ExcludeFromCodeCoverage, System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]")]
    public async Task Given_an_attribute_replace_rule_When_fixed_Then_only_that_attribute_is_replaced(string match, string replace, string attributes, string expected)
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().Matching(match).ReplacingWith(replace))
            .WithSource("Code.cs", $"using System;\nusing System.Diagnostics.CodeAnalysis;\npublic class C\n{{\n    {attributes}\n    public void M() {{ }}\n}}\n");

        string fixedCode = await host.FixEachAsync("Code.cs");

        fixedCode.ShouldContain($"    {expected}\n    public void M() {{ }}");
    }

    [Fact]
    public async Task Given_an_attribute_replace_rule_whose_replace_is_not_an_attribute_When_compiled_Then_it_is_an_invalid_rule()
    {
        RuleBuilder rule = A.Rule().Matching("[System.Obsolete]").ReplacingWith("System.Obsolete");

        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(rule, "public class C { }");

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe("SR9999");
    }
}
