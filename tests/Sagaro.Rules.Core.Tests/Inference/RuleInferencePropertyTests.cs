using CsCheck;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class RuleInferencePropertyTests
{
    private static readonly Gen<string> Argument = Gen.OneOf("a", "b", "count", "order.Total", "user.Name", "h(a)", "a.B.c", "1", "\"s\"");

    /// <summary><c>Old(args)</c> rewritten to <c>New(some args, reordered)</c> or <c>arg.New(other args)</c>.</summary>
    private static readonly Gen<(string Before, string After)> Rewrite =
        from args in Argument.Array[1, 4]
        from keep in Gen.Int[1, args.Length]
        from picked in Gen.Shuffle(args.ToArray(), keep)
        from asReceiver in Gen.Bool
        select (
            $"Old({string.Join(", ", args)})",
            asReceiver ? $"{picked[0]}.New({string.Join(", ", picked.Skip(1))})" : $"New({string.Join(", ", picked)})");

    [Fact]
    public void Given_any_rewrite_of_a_call_When_inferred_Then_the_rule_round_trips_and_compiles()
    {
        Rewrite.Sample(pair =>
        {
            InferenceResult result = RuleInference.Infer(pair.Before, pair.After);

            result.Status.ShouldBe(InferenceStatus.Success);
            result.ShouldCompile();
            result.ShouldRoundTrip(pair.Before, pair.After);
        });
    }
}
