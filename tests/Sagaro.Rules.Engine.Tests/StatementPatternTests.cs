using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class StatementPatternTests
{
    private static RuleBuilder ThrowIfNullRule() => A.Rule()
        .WithId("SR0004")
        .Matching("if ($x$ == null) throw new System.ArgumentNullException(nameof($x$));")
        .ReplacingWith("System.ArgumentNullException.ThrowIfNull($x$);");

    private static async Task<ImmutableArray<Diagnostic>> DiagnoseAsync(RuleBuilder rule, string code) =>
        await new TestHost().WithRule(rule).WithSource("Code.cs", "using System;\nusing System.Threading.Tasks;\n" + code).DiagnosticsAsync(new SagaroRulesAnalyzer());

    [Fact]
    public async Task Given_a_null_check_statement_rule_When_code_has_the_null_check_Then_it_is_reported_on_the_statement()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(ThrowIfNullRule(), """
            public class C
            {
                public void M(string name)
                {
                    if (name == null) throw new ArgumentNullException(nameof(name));
                }
            }
            """);

        Diagnostic diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length)
            .ShouldBe("if (name == null) throw new ArgumentNullException(nameof(name));");
    }

    [Fact]
    public async Task Given_a_single_statement_pattern_When_code_puts_the_statement_in_braces_Then_it_is_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(ThrowIfNullRule(), """
            public class C
            {
                public void M(string name)
                {
                    if (name == null)
                    {
                        throw new ArgumentNullException(nameof(name));
                    }
                }
            }
            """);

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_a_null_check_statement_rule_When_the_names_differ_Then_it_is_not_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(ThrowIfNullRule(), """
            public class C
            {
                public void M(string name, string other)
                {
                    if (name == null) throw new ArgumentNullException(nameof(other));
                }
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_null_check_statement_rule_When_code_throws_a_lookalike_exception_Then_it_is_not_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(ThrowIfNullRule(), """
            public class ArgumentNullException : Exception { public ArgumentNullException(string name) { } }
            public class C
            {
                public void M(string name)
                {
                    if (name == null) throw new ArgumentNullException(nameof(name));
                }
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_null_check_statement_rule_When_the_if_has_an_else_Then_it_is_not_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(ThrowIfNullRule(), """
            public class C
            {
                public int M(string name)
                {
                    if (name == null) throw new ArgumentNullException(nameof(name));
                    else return 1;
                }
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_null_check_statement_rule_When_fixed_Then_the_statement_is_replaced_and_its_comment_kept()
    {
        TestHost host = new TestHost().WithRule(ThrowIfNullRule()).WithSource("Code.cs", """
            using System;
            public class C
            {
                public void M(string name)
                {
                    // guard
                    if (name == null)
                    {
                        throw new ArgumentNullException(nameof(name));
                    }

                    Console.WriteLine(name);
                }
            }
            """);

        string fixedCode = await host.FixEachAsync("Code.cs");

        fixedCode.ShouldContain("        // guard\n        System.ArgumentNullException.ThrowIfNull(name);\n\n        Console.WriteLine(name);");
    }

    [Fact]
    public async Task Given_a_statement_rule_When_fix_all_runs_Then_every_statement_in_the_document_is_replaced()
    {
        TestHost host = new TestHost().WithRule(ThrowIfNullRule()).WithSource("Code.cs", """
            using System;
            public class C
            {
                public void M(string a, object b)
                {
                    if (a == null) throw new ArgumentNullException(nameof(a));
                    if (b == null) throw new ArgumentNullException(nameof(b));
                }
            }
            """);

        string fixedCode = await host.FixAllInDocumentAsync("Code.cs", "SR0004");

        fixedCode.ShouldContain("System.ArgumentNullException.ThrowIfNull(a);\n        System.ArgumentNullException.ThrowIfNull(b);");
    }

    [Fact]
    public async Task Given_an_expression_statement_pattern_When_code_calls_it_as_a_statement_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$t$.Wait();");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public void M(Task t) { t.Wait(); } }");

        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_an_expression_statement_pattern_When_the_call_is_not_a_statement_Then_it_is_not_reported()
    {
        RuleBuilder rule = A.Rule().Matching("$t$.Wait();");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, "public class C { public bool M(Task t) { return t.Wait(10); } }");

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_throw_statement_pattern_When_code_throws_it_Then_it_is_reported()
    {
        RuleBuilder rule = A.Rule().Matching("throw new System.NotImplementedException();");

        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync(rule, """
            public class C
            {
                public void M() { throw new NotImplementedException(); }
                public void N() { throw new NotSupportedException(); }
            }
            """);

        diagnostics.ShouldHaveSingleItem();
    }
}
