using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class InvalidRuleTests
{
    private const string UsesNow = "public class C { public System.DateTime M() => System.DateTime.Now; }";

    [Theory]
    [InlineData("SR0004", "System.Console.WriteLine(1); System.Console.WriteLine(2);")]
    [InlineData("SR9001", "System.DateTime.Now")]
    public async Task Given_a_rule_with_several_statements_or_an_id_outside_the_pool_When_the_analyzer_runs_Then_only_an_invalid_rule_is_reported(string id, string match)
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(A.Rule().WithId(id).Matching(match), UsesNow);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe("SR9999");
    }

    [Fact]
    public async Task Given_a_rule_with_a_bad_match_When_the_analyzer_runs_Then_the_invalid_rule_names_the_file_and_points_at_the_match_line()
    {
        RuleBuilder rule = A.Rule().WithId("SR0004").WithTitle("Broken").Matching("System.DateTime.Now +");

        Diagnostic diagnostic = (await TestHost.DiagnoseAsync(rule, "public class C { }")).ShouldHaveSingleItem();

        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldStartWith("SR0004-rule.yaml: 'match' isn't valid C#:");
        FileLinePositionSpan span = diagnostic.Location.GetLineSpan();
        span.Path.ShouldBe(rule.Path);
        span.StartLinePosition.Line.ShouldBe(2);
    }

    [Fact]
    public async Task Given_a_rule_with_an_unknown_key_When_code_matches_Then_the_key_is_reported_and_the_rule_still_runs()
    {
        ImmutableArray<Diagnostic> diagnostics = await TestHost.DiagnoseAsync(A.Rule().WithId("SR0002").WithLine("colour: red"), UsesNow);

        diagnostics.Select(d => d.Id).ShouldBe(["SR0002", "SR9999"], ignoreOrder: true);
    }
}
