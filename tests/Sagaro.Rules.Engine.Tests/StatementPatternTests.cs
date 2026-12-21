using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class StatementPatternTests
{
    private const string Usings = "using System;\nusing System.Threading.Tasks;\n";

    private static RuleBuilder ThrowIfNullRule() => A.Rule()
        .WithId("SR0004")
        .Matching("if ($x$ == null) throw new System.ArgumentNullException(nameof($x$));")
        .ReplacingWith("System.ArgumentNullException.ThrowIfNull($x$);");

    [Theory]
    [InlineData("if (name == null) throw new ArgumentNullException(nameof(name));")]
    [InlineData("if (name == null) { throw new ArgumentNullException(nameof(name)); }")]
    public async Task Given_a_null_check_rule_When_code_has_the_null_check_with_or_without_braces_Then_the_statement_is_reported(string statement)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(ThrowIfNullRule(), Usings + $"public class C {{ public void M(string name) {{ {statement} }} }}");

        TestHost.ReportedCode(diagnostics).ShouldBe([statement]);
    }

    [Theory]
    [InlineData("the names differ", "public class C { public void M(string name, string other) { if (name == null) throw new ArgumentNullException(nameof(other)); } }")]
    [InlineData("a lookalike exception", """
        public class ArgumentNullException : Exception { public ArgumentNullException(string name) { } }
        public class C { public void M(string name) { if (name == null) throw new ArgumentNullException(nameof(name)); } }
        """)]
    [InlineData("the if has an else", "public class C { public int M(string name) { if (name == null) throw new ArgumentNullException(nameof(name)); else return 1; } }")]
    public async Task Given_a_null_check_rule_When_the_statement_differs_Then_it_is_not_reported(string scenario, string code)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(ThrowIfNullRule(), Usings + code);

        diagnostics.ShouldBeEmpty(scenario);
    }

    [Theory]
    [InlineData("$t$.Wait();", "public void M(Task t) { t.Wait(); }", "t.Wait();")]
    [InlineData("$t$.Wait();", "public bool M(Task t) { return t.Wait(10); }")]
    [InlineData("throw new System.NotImplementedException();", "public void M() { throw new NotImplementedException(); } public void N() { throw new NotSupportedException(); }", "throw new NotImplementedException();")]
    public async Task Given_a_call_or_throw_statement_pattern_When_analyzed_Then_only_that_statement_is_reported(string match, string members, params string[] reported)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(A.Rule().Matching(match), Usings + $"public class C {{ {members} }}");

        TestHost.ReportedCode(diagnostics).ShouldBe(reported);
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
}
