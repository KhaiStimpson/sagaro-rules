using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class TypeConstraintTests
{
    private const string Tasks = """
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        public sealed class Charge { public string Result { get; set; } = ""; }
        public class C
        {
            public void Wait(Task plain, Task<int> typed) { plain.Wait(); typed.Wait(); }
            public int Read(Task<int> number, Task<string> text, Charge charge) => number.Result + text.Result.Length + charge.Result.Length;
            public int Count(List<string> list, int[] array, IEnumerable<int> sequence) => list.Count() + array.Count() + sequence.Count();
        }
        """;

    private static async Task<ImmutableArray<Diagnostic>> DiagnosticsAsync(string match, string code = Tasks)
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0001").Matching(match))
            .WithSource("Code.cs", code);
        return await host.DiagnosticsAsync(new SagaroRulesAnalyzer());
    }

    private static string[] Reported(ImmutableArray<Diagnostic> diagnostics) =>
        [.. diagnostics.Where(d => d.Id == "SR0001").Select(d => d.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(d.Location.SourceSpan))];

    [Fact]
    public async Task Given_a_Task_constraint_When_Wait_is_called_on_a_Task_of_T_Then_it_is_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync("$task:System.Threading.Tasks.Task$.Wait()");

        Reported(diagnostics).ShouldBe(["plain.Wait()", "typed.Wait()"]);
    }

    [Fact]
    public async Task Given_an_open_generic_constraint_When_Result_is_read_Then_every_construction_is_reported_and_a_lookalike_is_not()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync("$task:System.Threading.Tasks.Task<>$.Result");

        Reported(diagnostics).ShouldBe(["number.Result", "text.Result"]);
    }

    [Fact]
    public async Task Given_an_open_generic_interface_constraint_When_implementing_types_are_used_Then_each_is_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync("$items:System.Collections.Generic.IEnumerable<>$.Count()");

        Reported(diagnostics).ShouldBe(["list.Count()", "array.Count()", "sequence.Count()"]);
    }

    [Fact]
    public async Task Given_a_closed_interface_constraint_When_only_some_receivers_convert_to_it_Then_only_those_are_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync("$items:System.Collections.Generic.IEnumerable<int>$.Count()");

        Reported(diagnostics).ShouldBe(["array.Count()", "sequence.Count()"]);
    }

    [Fact]
    public async Task Given_a_base_class_constraint_When_a_derived_instance_is_used_Then_it_is_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync("$animal:Zoo.Animal$.Feed()", """
            namespace Zoo;
            public class Animal { public void Feed() { } }
            public sealed class Dog : Animal { }
            public class Keeper { public void Run(Dog dog, Animal animal) { dog.Feed(); animal.Feed(); } }
            """);

        Reported(diagnostics).ShouldBe(["dog.Feed()", "animal.Feed()"]);
    }

    [Fact]
    public async Task Given_a_keyword_constraint_When_a_value_needs_a_numeric_conversion_Then_it_is_not_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync("System.Math.Abs($value:long$)", """
            public class C { public long M(int small, long big) => System.Math.Abs(small) + System.Math.Abs(big); }
            """);

        Reported(diagnostics).ShouldBe(["System.Math.Abs(big)"]);
    }

    [Fact]
    public async Task Given_a_constraint_naming_a_type_that_does_not_exist_When_the_analyzer_runs_Then_one_invalid_rule_names_the_full_name()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync("$task:Task$.Wait()");

        Diagnostic diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("SR9999");
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            "SR0001-rule.yaml: $task:Task$ names a type that doesn't exist here: Task. Use the full name, e.g. System.Threading.Tasks.Task.");
    }

    [Fact]
    public async Task Given_a_constraint_with_an_unknown_type_argument_When_the_analyzer_runs_Then_the_invalid_rule_suggests_the_open_generic()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnosticsAsync("$task:System.Threading.Tasks.Task<TResult>$.Result");

        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            "SR0001-rule.yaml: $task:System.Threading.Tasks.Task<TResult>$ names a type that doesn't exist here: TResult. "
            + "To match any System.Threading.Tasks.Task<...>, write System.Threading.Tasks.Task<>.");
    }
}
