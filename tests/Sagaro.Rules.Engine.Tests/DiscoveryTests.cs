using Microsoft.CodeAnalysis;
using Sagaro.Rules.Engine.Discovery;

namespace Sagaro.Rules.Engine.Tests;

public sealed class DiscoveryTests
{
    private static TestHost HostWithBypassedWrapper() => new TestHost()
        .WithSource("Ext.cs", Snippets.IsBlankExtension)
        .WithSource("Code.cs", "public class C { public bool M(string a) => string.IsNullOrWhiteSpace(a) && string.IsNullOrWhiteSpace(a + a); }");

    [Fact]
    public async Task Given_a_wrapper_that_call_sites_bypass_When_discovery_runs_Then_it_suggests_a_rule_with_the_call_count()
    {
        TestHost host = HostWithBypassedWrapper();

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new DiscoveryAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Id.ShouldBe("SR9000");
        diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("2 call sites");
    }

    [Fact]
    public async Task Given_a_wrapper_that_call_sites_bypass_When_discovery_runs_Then_the_suggestion_carries_the_rule_pattern()
    {
        TestHost host = HostWithBypassedWrapper();

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new DiscoveryAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Properties[DiscoveryAnalyzer.PropMatch].ShouldBe("string.IsNullOrWhiteSpace($value:string$)");
        diagnostic.Properties[DiscoveryAnalyzer.PropReplace].ShouldBe("$value$.IsBlank()");
    }
}
