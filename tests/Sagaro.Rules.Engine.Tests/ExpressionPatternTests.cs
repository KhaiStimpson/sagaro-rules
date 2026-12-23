using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class ExpressionPatternTests
{
    /// <summary>A file with <paramref name="member"/> in a class, next to a method with an optional argument and a lookalike of Enumerable.Empty.</summary>
    private static string InClass(string member) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Net.Http;
        using System.Threading.Tasks;

        public static class Log { public static void Write(string message, int level = 0) { } }
        public static class Fake { public static T[] Empty<T>() => new T[0]; }
        public class C { {{member}} }
        """;

    [Theory]
    [InlineData("conditional access", "$s:string$?.Trim()", "public string? M(string? s) => s?.Trim();", "s?.Trim()")]
    [InlineData("conditional member read", "$s:string$?.Length", "public int? M(string? s) => s?.Length;", "s?.Length")]
    [InlineData("a ban written with a dot covers conditional access", "$s:string$.Trim()", "public string? M(string? s) => s?.Trim();", ".Trim()")]
    [InlineData("target-typed new", "new System.Net.Http.HttpClient()", "public void M() { HttpClient c = new(); }", "new()")]
    [InlineData("a ban on new covers an object initializer", "new System.Net.Http.HttpClient()", "public void M() { _ = new HttpClient { Timeout = TimeSpan.Zero }; HttpClient c = new() { Timeout = TimeSpan.Zero }; }", "new HttpClient { Timeout = TimeSpan.Zero }", "new() { Timeout = TimeSpan.Zero }")]
    [InlineData("method group of an overloaded method", "System.Threading.Thread.Sleep", "public Action<int> M() => System.Threading.Thread.Sleep;", "System.Threading.Thread.Sleep")]
    [InlineData("named arguments out of order", "System.Math.Round($value$, $digits$)", "public double M(double x) => Math.Round(digits: 2, value: x);", "Math.Round(digits: 2, value: x)")]
    [InlineData("optional argument left out or given its default", "Log.Write($message$)", "public void M() { Log.Write(\"a\"); Log.Write(\"b\", level: 0); }", "Log.Write(\"a\")", "Log.Write(\"b\", level: 0)")]
    [InlineData("optional argument named by the pattern", "Log.Write($message$, level: 2)", "public void M() { Log.Write(level: 2, message: \"a\"); }", "Log.Write(level: 2, message: \"a\")")]
    [InlineData("explicit type arguments", "$q$.Select($f$)", "public object M(List<int> items) => items.Select<int, int>(i => i * 2);", "items.Select<int, int>(i => i * 2)")]
    [InlineData("inferred type arguments", "$q$.Select($f$)", "public object M(List<int> items) => items.Select(i => i * 2);", "items.Select(i => i * 2)")]
    [InlineData("await", "await $task$.ConfigureAwait(false)", "public async Task M(Task t) => await t.ConfigureAwait(false);", "await t.ConfigureAwait(false)")]
    [InlineData("await of one overload", "await System.Threading.Tasks.Task.Delay($ms$)", "public async Task M(System.Threading.CancellationToken ct) { await Task.Delay(100); await Task.Delay(100, ct); }", "await Task.Delay(100)")]
    [InlineData("blocking Result", "$t$.Result", "public int M(Task<int> t) => t.Result;", "t.Result")]
    [InlineData("blocking Wait", "$t$.Wait()", "public void M(Task t) => t.Wait();", "t.Wait()")]
    [InlineData("lambda with another parameter name", "$q$.Select(x => x)", "public object M(List<int> items) => items.Select(i => i);", "items.Select(i => i)")]
    [InlineData("Count() != 0", "$source$.Count() != 0", "public bool M(List<int> items) => items.Count() != 0;", "items.Count() != 0")]
    [InlineData("Count() >= 1", "$source$.Count() >= 1", "public bool M(List<int> items) => items.Count() >= 1;", "items.Count() >= 1")]
    [InlineData("comparison the other way round", "$source$.Count() > 0", "public bool M(List<int> items) => 0 < items.Count();", "0 < items.Count()")]
    [InlineData("null comparison either way round", "$x$ == null", "public bool M(object? o) => o == null || null == o;", "o == null", "null == o")]
    [InlineData("negation only", "!string.IsNullOrEmpty($s$)", "public bool M(string s) => !string.IsNullOrEmpty(s) && string.IsNullOrEmpty(s);", "!string.IsNullOrEmpty(s)")]
    public async Task Given_an_expression_pattern_When_code_means_the_same_Then_it_is_reported(string scenario, string match, string member, params string[] reported)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(A.Rule().Matching(match), InClass(member));

        TestHost.ReportedCode(diagnostics).ShouldBe(reported, scenario);
    }

    [Theory]
    [InlineData("plain member access", "$s:string$?.Trim()", "public string M(string s) => s.Trim();")]
    [InlineData("target-typed new of another type", "new System.Net.Http.HttpClient()", "public void M() { System.Text.StringBuilder c = new(); }")]
    [InlineData("optional argument with another value", "Log.Write($message$)", "public void M() { Log.Write(\"a\", 2); }")]
    [InlineData("new with an argument", "new System.Net.Http.HttpClient()", "public void M(HttpMessageHandler h) { _ = new HttpClient(h) { Timeout = TimeSpan.Zero }; }")]
    [InlineData("a call, by the method's bare name", "System.Threading.Thread.Sleep", "public void M() => System.Threading.Thread.Sleep(1);")]
    [InlineData("method group of a lookalike", "System.Linq.Enumerable.Empty", "public Func<int[]> M() => Fake.Empty<int>;")]
    [InlineData("lookalike generic method", "System.Linq.Enumerable.Empty<$T$>()", "public int[] M() => Fake.Empty<int>();")]
    [InlineData("another generic type", "new System.Collections.Generic.List<$T$>()", "public object M() => new HashSet<string>();")]
    [InlineData("await with another argument", "await $task$.ConfigureAwait(false)", "public async Task M(Task t) => await t.ConfigureAwait(true);")]
    [InlineData("another inner call in the chain", "$q$.Where($pred$).Count()", "public int M(List<int> items) => items.Select(i => i).Count();")]
    [InlineData("lambda with another body", "$q$.Select(x => x)", "public object M(List<int> items, int k) => items.Select(i => k);")]
    [InlineData("Count() > 1", "$source$.Count() > 0", "public bool M(List<int> items) => items.Count() > 1;")]
    [InlineData("Count property", "$source$.Count() > 0", "public bool M(List<int> items) => items.Count > 0;")]
    [InlineData("Count() >= 0", "$source$.Count() > 0", "public bool M(List<int> items) => items.Count() >= 0;")]
    [InlineData("!= null", "$x$ == null", "public bool M(object? o) => o != null;")]
    public async Task Given_an_expression_pattern_When_code_means_something_else_Then_it_is_not_reported(string scenario, string match, string member)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(A.Rule().Matching(match), InClass(member));

        diagnostics.ShouldBeEmpty(scenario);
    }

    [Theory]
    [InlineData("conditional access", "$s:string$.Trim()", "$s$.TrimEnd()", "public string? M(string? s) => s?.Trim();")]
    [InlineData("object initializer", "new HttpClient()", "Log.Client()", "public object M() => new HttpClient { Timeout = TimeSpan.Zero };")]
    [InlineData("another literal", "\"\"", "string.Empty", "public string M() => \" \";")]
    [InlineData("attribute argument", "\"\"", "string.Empty", "[Obsolete(\"\")] public void M() { }")]
    [InlineData("const", "\"\"", "string.Empty", "private const string Empty = \"\";")]
    [InlineData("case label", "\"\"", "string.Empty", "public int M(string s) { switch (s) { case \"\": return 1; default: return 0; } }")]
    [InlineData("parameter default", "\"\"", "string.Empty", "public void M(string s = \"\") { }")]
    [InlineData("is pattern", "\"\"", "string.Empty", "public bool M(string s) => s is \"\";")]
    public async Task Given_a_replace_rule_When_the_replacement_would_not_be_equivalent_Then_it_is_not_reported(string scenario, string match, string replace, string member)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(A.Rule().Matching(match).ReplacingWith(replace), InClass(member));

        diagnostics.ShouldBeEmpty(scenario);
    }

    [Theory]
    [InlineData("new System.Collections.Generic.List<$T$>()", "Use a collection expression for List<$T$>", "public object M() => new List<string>();", "Use a collection expression for List<string>")]
    [InlineData("$list$.ForEach($action$)", "Use foreach instead of ForEach($action$)", "public void M(List<int> items) => items.ForEach(x => Console.WriteLine(x));", "Use foreach instead of ForEach(x => Console.WriteLine(x))")]
    public async Task Given_a_message_with_a_placeholder_When_code_matches_Then_the_message_shows_the_bound_type_or_lambda(string match, string message, string member, string expected)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(A.Rule().Matching(match).WithMessage(message), InClass(member));

        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldStartWith(expected);
    }

    [Theory]
    [InlineData("$s:string$?.Trim()", "$s$?.TrimEnd()", "public string? M(string? s) => s?.Trim();", "=> s?.TrimEnd();")]
    [InlineData("System.Math.Round($value$, $digits$)", "System.Math.Round($value$, $digits$, System.MidpointRounding.AwayFromZero)", "public double M(double x) => Math.Round(digits: 2, value: x);", "=> System.Math.Round(x, 2, System.MidpointRounding.AwayFromZero);")]
    [InlineData("System.Linq.Enumerable.Empty<$T$>()", "System.Array.Empty<$T$>()", "public IEnumerable<int> M() => Enumerable.Empty<int>();", "=> System.Array.Empty<int>();")]
    [InlineData("$q$.Where($pred$).Count()", "$q$.Count($pred$)", "public int M(List<int> items) => items.Where(i => i > 1).Count();", "=> items.Count(i => i > 1);")]
    [InlineData("$source$.Count() > 0", "$source$.Any()", "public bool M(List<int> items) => items.Count() > 0;", "=> items.Any();")]
    [InlineData("\"\"", "string.Empty", "public string M() => \"\";", "=> string.Empty;")]
    public async Task Given_a_replace_rule_When_fixed_Then_the_bound_code_is_moved_into_the_replacement(string match, string replace, string member, string expected)
    {
        TestHost host = new TestHost().WithRule(A.Rule().Matching(match).ReplacingWith(replace)).WithSource("Code.cs", InClass(member));

        string fixedCode = await host.FixEachAsync("Code.cs");

        fixedCode.ShouldContain(expected);
    }
}
