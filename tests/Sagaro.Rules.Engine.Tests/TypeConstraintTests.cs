using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class TypeConstraintTests
{
    private const string Code = """
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        public sealed class Charge { public string Result { get; set; } = ""; }
        public class C
        {
            public void Wait(Task plain, Task<int> typed) { plain.Wait(); typed.Wait(); }
            public int Read(Task<int> number, Task<string> text, Charge charge) => number.Result + text.Result.Length + charge.Result.Length;
            public int Count(List<string> list, int[] array, IEnumerable<int> sequence) => list.Count() + array.Count() + sequence.Count();
            public long Abs(int small, long big) => System.Math.Abs(small) + System.Math.Abs(big);
            public void Feed(Zoo.Dog dog, Zoo.Animal animal) { dog.Feed(); animal.Feed(); }
        }
        namespace Zoo
        {
            public class Animal { public void Feed() { } }
            public sealed class Dog : Animal { }
        }
        """;

    [Theory]
    [InlineData("a Task is also a Task<T>", "$task:System.Threading.Tasks.Task$.Wait()", "plain.Wait()", "typed.Wait()")]
    [InlineData("open generic: every construction, no lookalike", "$task:System.Threading.Tasks.Task<>$.Result", "number.Result", "text.Result")]
    [InlineData("open generic interface: implementing types", "$items:System.Collections.Generic.IEnumerable<>$.Count()", "list.Count()", "array.Count()", "sequence.Count()")]
    [InlineData("closed interface: only receivers that convert", "$items:System.Collections.Generic.IEnumerable<int>$.Count()", "array.Count()", "sequence.Count()")]
    [InlineData("base class: derived instances", "$animal:Zoo.Animal$.Feed()", "dog.Feed()", "animal.Feed()")]
    [InlineData("keyword: no numeric conversion", "System.Math.Abs($value:long$)", "System.Math.Abs(big)")]
    public async Task Given_a_type_constraint_When_analyzed_Then_only_values_of_that_type_are_reported(string scenario, string match, params string[] reported)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(A.Rule().Matching(match), Code);

        TestHost.ReportedCode(diagnostics).ShouldBe(reported, scenario);
    }

    [Theory]
    [InlineData("$task:Task$.Wait()", "$task:Task$ names a type that doesn't exist here: Task. Use the full name, e.g. System.Threading.Tasks.Task.")]
    [InlineData("$task:System.Threading.Tasks.Task<TResult>$.Result", "$task:System.Threading.Tasks.Task<TResult>$ names a type that doesn't exist here: TResult. "
        + "To match any System.Threading.Tasks.Task<...>, write System.Threading.Tasks.Task<>.")]
    public async Task Given_a_constraint_naming_a_type_that_does_not_exist_When_the_analyzer_runs_Then_one_invalid_rule_says_what_to_write(string match, string message)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(A.Rule().Matching(match), Code);

        Diagnostic diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("SR9999");
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe("SR0001-rule.yaml: " + message);
    }
}
