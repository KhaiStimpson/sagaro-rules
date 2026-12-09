using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class DiagnosticPresentationTests
{
    private const string UsesNow = "public class C { public System.DateTime M() => System.DateTime.Now; }";

    [Fact]
    public async Task Given_a_rule_with_a_help_url_When_it_is_reported_Then_the_diagnostic_links_to_it()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002").WithHelpUrl("https://wiki.contoso.com/SR0002"))
            .WithSource("Code.cs", UsesNow);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Descriptor.HelpLinkUri.ShouldBe("https://wiki.contoso.com/SR0002");
    }

    [Fact]
    public async Task Given_a_rule_without_a_help_url_When_it_is_reported_Then_the_diagnostic_links_to_the_shared_rule_page()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002"))
            .WithSource("Code.cs", UsesNow);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Descriptor.HelpLinkUri.ShouldBe("https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/rule.md");
    }

    [Fact]
    public async Task Given_an_invalid_rule_file_When_it_is_reported_Then_the_diagnostic_links_to_the_SR9999_page()
    {
        TestHost host = new TestHost()
            .WithRuleFile(@"C:\repo\.sagaro\rules\SR0004-bad.yaml", "id: SR0004\nseverity: loud\nmatch: System.DateTime.Now")
            .WithSource("Code.cs", "public class C { }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Descriptor.HelpLinkUri.ShouldBe("https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/SR9999.md");
    }

    [Fact]
    public async Task Given_a_discovery_suggestion_When_it_is_reported_Then_the_diagnostic_links_to_the_SR9000_page()
    {
        TestHost host = new TestHost()
            .WithSource("Ext.cs", Snippets.IsBlankExtension)
            .WithSource("Code.cs", "public class C { public bool M(string a) => string.IsNullOrWhiteSpace(a); }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new Discovery.DiscoveryAnalyzer())).First(d => d.Id == "SR9000");

        diagnostic.Descriptor.HelpLinkUri.ShouldBe("https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/SR9000.md");
    }

    [Fact]
    public async Task Given_a_rule_with_a_title_When_it_is_reported_Then_the_diagnostic_title_is_the_rule_title()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002").WithTitle("Don't use DateTime.Now"))
            .WithSource("Code.cs", UsesNow);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Descriptor.Title.ToString(CultureInfo.InvariantCulture).ShouldBe("Don't use DateTime.Now");
    }

    [Fact]
    public async Task Given_an_error_rule_When_it_is_reported_Then_its_severity_is_the_descriptor_default()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002").WithSeverity("error"))
            .WithSource("Code.cs", UsesNow);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Error);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task Given_a_rule_When_it_is_reported_Then_the_message_ends_with_the_id_and_rule_file()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002").WithMessage("Use IClock.Now"))
            .WithSource("Code.cs", UsesNow);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe("Use IClock.Now (SR0002, SR0002-rule.yaml)");
    }
}
