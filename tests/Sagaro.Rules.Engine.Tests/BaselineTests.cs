using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class BaselineTests
{
    private const string NowCode = "System . DateTime . Now";

    private const string OneViolation = """
        public class C
        {
            public System.DateTime M() => System.DateTime.Now;
        }
        """;

    private static BaselineBuilder BaselinedM() => A.Baseline().ForRule("SR0001").WithViolation("src/Test/Code.cs", "C.M", NowCode);

    private static Task<ImmutableArray<Diagnostic>> DiagnosticsAsync(string code, BaselineBuilder baseline) =>
        new TestHost().WithRule(A.Rule()).WithBaseline(baseline).WithSource("Code.cs", code).DiagnosticsAsync(new SagaroRulesAnalyzer());

    [Fact]
    public async Task Given_a_baselined_violation_When_analyzed_Then_it_is_reported_as_hidden()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync(OneViolation, BaselinedM());

        Diagnostic diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Hidden);
        diagnostic.Properties[SagaroRulesAnalyzer.PropBaselined].ShouldBe("true");
    }

    [Theory]
    [InlineData("lines added above", """
        // a new comment

        using System;

        public class C
        {


            public System.DateTime M() => System.DateTime.Now;
        }
        """, DiagnosticSeverity.Hidden)]
    [InlineData("an identical one in the same member", """
        public class C
        {
            public System.DateTime M() => System.DateTime.Now > System.DateTime.Now ? default : default;
        }
        """, DiagnosticSeverity.Hidden, DiagnosticSeverity.Warning)]
    [InlineData("an identical one in another member", """
        public class C
        {
            public System.DateTime M() => System.DateTime.Now;
            public System.DateTime N() => System.DateTime.Now;
        }
        """, DiagnosticSeverity.Hidden, DiagnosticSeverity.Warning)]
    public async Task Given_a_baselined_violation_When_the_file_changes_Then_it_stays_hidden_and_new_ones_have_full_severity(string change, string code, params DiagnosticSeverity[] expected)
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync(code, BaselinedM());

        diagnostics.Select(d => d.Severity).ShouldBe(expected, change);
    }

    [Fact]
    public async Task Given_a_baselined_violation_in_a_linked_file_When_the_compiler_names_it_by_the_path_in_the_project_file_Then_it_is_hidden()
    {
        ImmutableArray<Diagnostic> diagnostics = await new TestHost()
            .WithRule(A.Rule())
            .WithBaseline(A.Baseline().ForRule("SR0001").WithViolation("src/Shared/Code.cs", "C.M", NowCode))
            .WithSource(@"..\Other\.\..\Shared\Code.cs", OneViolation)
            .DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.ShouldHaveSingleItem().Severity.ShouldBe(DiagnosticSeverity.Hidden);
    }

    [Theory]
    [InlineData("WarningsAsErrors")]
    [InlineData("TreatWarningsAsErrors")]
    [InlineData(".editorconfig")]
    public async Task Given_a_rule_raised_to_an_error_When_analyzed_Then_only_violations_that_are_not_baselined_are_errors(string setting)
    {
        TestHost host = new TestHost().WithRule(A.Rule()).WithBaseline(BaselinedM()).WithSource("Code.cs", """
            public class C
            {
                public System.DateTime M() => System.DateTime.Now > System.DateTime.Now ? default : default;
            }
            """);
        host = setting switch
        {
            "WarningsAsErrors" => host.WithWarningsAsErrors("SR0001"),
            "TreatWarningsAsErrors" => host.WithWarningsAsErrors(),
            _ => host.WithEditorConfig("[*.cs]\ndotnet_diagnostic.SR0001.severity = error\n"),
        };

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.Select(d => d.Severity).ShouldBe([DiagnosticSeverity.Hidden, DiagnosticSeverity.Error]);
    }

    [Fact]
    public async Task Given_a_baseline_for_another_rule_When_analyzed_Then_the_violation_keeps_its_severity()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync(OneViolation, A.Baseline().ForRule("SR0002").WithViolation("src/Test/Code.cs", "C.M", NowCode));

        diagnostics.ShouldHaveSingleItem().Severity.ShouldBe(DiagnosticSeverity.Warning);
    }

    [Fact]
    public async Task Given_a_baseline_that_is_not_json_When_analyzed_Then_the_violation_keeps_its_severity()
    {
        ImmutableArray<Diagnostic> diagnostics = await new TestHost()
            .WithRule(A.Rule())
            .WithRuleFile(BaselinedM().Path, "{ not json")
            .WithSource("Code.cs", OneViolation)
            .DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.ShouldHaveSingleItem().Severity.ShouldBe(DiagnosticSeverity.Warning);
    }
}
