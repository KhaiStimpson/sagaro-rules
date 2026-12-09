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

    [Fact]
    public async Task Given_a_baselined_violation_When_lines_are_added_above_it_Then_it_is_still_hidden()
    {
        string shifted = "// a new comment\n\nusing System;\n\n" + OneViolation.Replace("public System.DateTime M()", "\n\n    public System.DateTime M()", StringComparison.Ordinal);

        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync(shifted, BaselinedM());

        diagnostics.ShouldHaveSingleItem().Severity.ShouldBe(DiagnosticSeverity.Hidden);
    }

    [Fact]
    public async Task Given_a_baselined_violation_When_an_identical_one_is_added_in_the_same_member_Then_the_new_one_has_full_severity()
    {
        const string Twice = """
            public class C
            {
                public System.DateTime M() => System.DateTime.Now > System.DateTime.Now ? default : default;
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync(Twice, BaselinedM());

        diagnostics.Select(d => d.Severity).ShouldBe([DiagnosticSeverity.Hidden, DiagnosticSeverity.Warning]);
    }

    [Fact]
    public async Task Given_a_baselined_violation_When_an_identical_one_is_added_in_another_member_Then_the_new_one_has_full_severity()
    {
        const string WithN = """
            public class C
            {
                public System.DateTime M() => System.DateTime.Now;
                public System.DateTime N() => System.DateTime.Now;
            }
            """;

        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync(WithN, BaselinedM());

        diagnostics.Select(d => d.Severity).ShouldBe([DiagnosticSeverity.Hidden, DiagnosticSeverity.Warning]);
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
