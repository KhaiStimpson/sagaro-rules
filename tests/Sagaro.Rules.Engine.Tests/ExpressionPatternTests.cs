using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class ExpressionPatternTests
{
    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Net.Http;
        using System.Threading.Tasks;

        """;

    private static async Task<ImmutableArray<Diagnostic>> DiagnoseAsync(RuleBuilder rule, string code) =>
        await new TestHost().WithRule(rule).WithSource("Code.cs", Usings + code).DiagnosticsAsync(new SagaroRulesAnalyzer());

    private static Task<string> FixAsync(RuleBuilder rule, string code) =>
        new TestHost().WithRule(rule).WithSource("Code.cs", Usings + code).FixEachAsync("Code.cs");

    private static string Message(Diagnostic diagnostic) => diagnostic.GetMessage(CultureInfo.InvariantCulture);

    [Fact]
    public async Task Given_a_conditional_access_pattern_When_code_uses_conditional_access_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$s:string$?.Trim()");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public string? M(string? s) => s?.Trim(); }");

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe("SR0001");
    }

    [Fact]
    public async Task Given_a_conditional_access_pattern_When_code_uses_plain_member_access_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$s:string$?.Trim()");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public string M(string s) => s.Trim(); }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_ban_rule_written_with_a_dot_When_code_uses_conditional_access_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$s:string$.Trim()");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public string? M(string? s) => s?.Trim(); }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_a_replace_rule_written_with_a_dot_When_code_uses_conditional_access_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$s:string$.Trim()").ReplacingWith("$s$.TrimEnd()");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public string? M(string? s) => s?.Trim(); }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_conditional_access_replace_rule_When_fixed_Then_the_conditional_access_is_kept()
    {
        RuleBuilder rule = A.Rule().Matching("$s:string$?.Trim()").ReplacingWith("$s$?.TrimEnd()");

        string fixedCode = await FixAsync(rule, "public class C { public string? M(string? s) => s?.Trim(); }");

        fixedCode.ShouldContain("=> s?.TrimEnd();");
    }

    [Fact]
    public async Task Given_a_conditional_member_pattern_When_code_reads_the_member_conditionally_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$s:string$?.Length");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public int? M(string? s) => s?.Length; }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_an_object_creation_pattern_When_code_uses_target_typed_new_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("new System.Net.Http.HttpClient()");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public void M() { HttpClient c = new(); } }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_an_object_creation_pattern_When_code_uses_target_typed_new_of_another_type_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("new System.Net.Http.HttpClient()");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public void M() { System.Text.StringBuilder c = new(); } }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_positional_pattern_When_code_passes_named_arguments_out_of_order_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("System.Math.Round($value$, $digits$)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public double M(double x) => Math.Round(digits: 2, value: x); }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_a_positional_replace_rule_When_code_passes_named_arguments_out_of_order_Then_the_fix_binds_by_parameter()
    {
        RuleBuilder rule = A.Rule().Matching("System.Math.Round($value$, $digits$)").ReplacingWith("System.Math.Round($value$, $digits$, System.MidpointRounding.AwayFromZero)");

        string fixedCode = await FixAsync(rule, "public class C { public double M(double x) => Math.Round(digits: 2, value: x); }");

        fixedCode.ShouldContain("System.Math.Round(x, 2, System.MidpointRounding.AwayFromZero)");
    }

    private const string Log = """
        public static class Log
        {
            public static void Write(string message, int level = 0) { }
        }

        """;

    [Fact]
    public async Task Given_a_pattern_without_an_optional_argument_When_code_passes_the_default_value_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("Log.Write($message$)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, Log + "public class C { public void M() { Log.Write(\"a\"); Log.Write(\"b\", level: 0); } }");

        diagnostics.Length.ShouldBe(2);
    }

    [Fact]
    public async Task Given_a_pattern_without_an_optional_argument_When_code_passes_another_value_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("Log.Write($message$)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, Log + "public class C { public void M() { Log.Write(\"a\", 2); } }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_pattern_naming_an_optional_argument_When_code_passes_it_by_name_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("Log.Write($message$, level: 2)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, Log + "public class C { public void M() { Log.Write(level: 2, message: \"a\"); } }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_a_generic_method_pattern_with_a_type_placeholder_When_code_calls_it_Then_the_type_is_bound()
    {
        RuleBuilder rule = A.Rule().Matching("System.Linq.Enumerable.Empty<$T$>()").ReplacingWith("System.Array.Empty<$T$>()");

        string fixedCode = await FixAsync(rule, "public class C { public IEnumerable<int> M() => Enumerable.Empty<int>(); }");

        fixedCode.ShouldContain("=> System.Array.Empty<int>();");
    }

    [Fact]
    public async Task Given_a_generic_method_pattern_When_code_calls_a_lookalike_generic_method_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("System.Linq.Enumerable.Empty<$T$>()");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, """
            public static class Fake { public static T[] Empty<T>() => new T[0]; }
            public class C { public int[] M() => Fake.Empty<int>(); }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_generic_type_creation_pattern_When_code_creates_it_Then_the_message_shows_the_type_argument()
    {
        RuleBuilder rule = A.Rule().Matching("new System.Collections.Generic.List<$T$>()").WithMessage("Use a collection expression for List<$T$>");

        Diagnostic diagnostic = (await DiagnoseAsync(rule, "public class C { public object M() => new List<string>(); }")).ShouldHaveSingleItem();

        Message(diagnostic).ShouldStartWith("Use a collection expression for List<string>");
    }

    [Fact]
    public async Task Given_a_generic_type_creation_pattern_When_code_creates_a_different_generic_type_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("new System.Collections.Generic.List<$T$>()");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public object M() => new HashSet<string>(); }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_pattern_without_type_arguments_When_code_writes_them_explicitly_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$q$.Select($f$)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public object M(List<int> items) => items.Select<int, int>(i => i * 2); }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_a_pattern_without_type_arguments_When_code_relies_on_inference_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$q$.Select($f$)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public object M(List<int> items) => items.Select(i => i * 2); }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_an_await_pattern_When_code_awaits_the_same_call_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("await $task$.ConfigureAwait(false)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public async Task M(Task t) => await t.ConfigureAwait(false); }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_an_await_pattern_When_code_awaits_with_a_different_argument_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("await $task$.ConfigureAwait(false)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public async Task M(Task t) => await t.ConfigureAwait(true); }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_await_of_a_static_call_pattern_When_code_awaits_it_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("await System.Threading.Tasks.Task.Delay($ms$)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, """
            public class C
            {
                public async Task M(System.Threading.CancellationToken ct)
                {
                    await Task.Delay(100);
                    await Task.Delay(100, ct);
                }
            }
            """);

        diagnostics.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("$t$.Result", "public class C { public int M(Task<int> t) => t.Result; }")]
    [InlineData("$t$.Wait()", "public class C { public void M(Task t) => t.Wait(); }")]
    public async Task Given_a_blocking_task_pattern_When_code_blocks_on_a_task_Then_it_is_reported(string match, string code)
    {
        RuleBuilder rule = A.Rule().Matching(match);

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, code);

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_a_placeholder_argument_When_code_passes_a_lambda_Then_the_placeholder_binds_the_lambda()
    {
        RuleBuilder rule = A.Rule().Matching("$list$.ForEach($action$)").WithMessage("Use foreach instead of ForEach($action$)");

        Diagnostic diagnostic = (await DiagnoseAsync(rule, "public class C { public void M(List<int> items) => items.ForEach(x => Console.WriteLine(x)); }")).ShouldHaveSingleItem();

        Message(diagnostic).ShouldStartWith("Use foreach instead of ForEach(x => Console.WriteLine(x))");
    }

    [Fact]
    public async Task Given_a_chained_pattern_with_a_lambda_placeholder_When_fixed_Then_the_lambda_moves_into_the_replacement()
    {
        RuleBuilder rule = A.Rule().Matching("$q$.Where($pred$).Count()").ReplacingWith("$q$.Count($pred$)");

        string fixedCode = await FixAsync(rule, "public class C { public int M(List<int> items) => items.Where(i => i > 1).Count(); }");

        fixedCode.ShouldContain("=> items.Count(i => i > 1);");
    }

    [Fact]
    public async Task Given_a_chained_pattern_When_the_inner_call_differs_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$q$.Where($pred$).Count()");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public int M(List<int> items) => items.Select(i => i).Count(); }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_pattern_with_a_lambda_When_code_uses_the_same_lambda_with_another_parameter_name_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$q$.Select(x => x)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public object M(List<int> items) => items.Select(i => i); }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_a_pattern_with_a_lambda_When_the_lambda_body_differs_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$q$.Select(x => x)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public object M(List<int> items, int k) => items.Select(i => k); }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_count_comparison_rule_When_fixed_Then_it_becomes_any()
    {
        RuleBuilder rule = A.Rule().Matching("$source$.Count() > 0").ReplacingWith("$source$.Any()");

        string fixedCode = await FixAsync(rule, "public class C { public bool M(List<int> items) => items.Count() > 0; }");

        fixedCode.ShouldContain("=> items.Any();");
    }

    [Theory]
    [InlineData("$source$.Count() != 0", "items.Count() != 0")]
    [InlineData("$source$.Count() >= 1", "items.Count() >= 1")]
    [InlineData("$source$.Count() > 0", "0 < items.Count()")]
    public async Task Given_a_count_comparison_rule_When_code_writes_that_comparison_Then_it_is_reported(string match, string expression)
    {
        RuleBuilder rule = A.Rule().Matching(match);

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, $"public class C {{ public bool M(List<int> items) => {expression}; }}");

        diagnostics.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("items.Count() > 1")]
    [InlineData("items.Count > 0")]
    [InlineData("items.Count() >= 0")]
    public async Task Given_a_count_comparison_rule_When_code_compares_differently_Then_it_is_not_reported(string expression)
    {
        RuleBuilder rule = A.Rule().Matching("$source$.Count() > 0");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, $"public class C {{ public bool M(List<int> items) => {expression}; }}");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_empty_string_literal_rule_When_fixed_Then_it_becomes_string_empty()
    {
        RuleBuilder rule = A.Rule().Matching("\"\"").ReplacingWith("string.Empty");

        string fixedCode = await FixAsync(rule, "public class C { public string M() => \"\"; }");

        fixedCode.ShouldContain("=> string.Empty;");
    }

    [Fact]
    public async Task Given_an_empty_string_literal_rule_When_code_has_a_non_empty_literal_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("\"\"").ReplacingWith("string.Empty");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public string M() => \" \"; }");

        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("[Obsolete(\"\")] public void M() { }")]
    [InlineData("private const string Empty = \"\";")]
    [InlineData("public int M(string s) { switch (s) { case \"\": return 1; default: return 0; } }")]
    [InlineData("public void M(string s = \"\") { }")]
    [InlineData("public bool M(string s) => s is \"\";")]
    public async Task Given_an_empty_string_literal_rule_When_the_literal_must_be_a_constant_Then_it_is_not_reported(string member)
    {
        RuleBuilder rule = A.Rule().Matching("\"\"").ReplacingWith("string.Empty");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { " + member + " }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_null_comparison_pattern_When_code_compares_either_way_round_Then_both_are_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$x$ == null");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public bool M(object? o) => o == null || null == o; }");

        diagnostics.Length.ShouldBe(2);
    }

    [Fact]
    public async Task Given_a_null_comparison_pattern_When_code_uses_not_equals_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$x$ == null");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public bool M(object? o) => o != null; }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_negation_pattern_When_code_negates_the_call_Then_it_is_reported_once()
    {
        RuleBuilder rule = A.Rule().Matching("!string.IsNullOrEmpty($s$)");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public bool M(string s) => !string.IsNullOrEmpty(s) && string.IsNullOrEmpty(s); }");

        diagnostics.ShouldHaveSingleItem();
    }
}
