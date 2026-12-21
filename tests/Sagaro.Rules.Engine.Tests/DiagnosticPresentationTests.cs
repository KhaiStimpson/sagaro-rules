using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class DiagnosticPresentationTests
{
    [Fact]
    public async Task Given_a_rule_with_its_own_texts_When_it_is_reported_Then_the_diagnostic_shows_them()
    {
        RuleBuilder rule = A.Rule()
            .WithId("SR0002")
            .WithTitle("Don't use DateTime.Now")
            .WithSeverity("error")
            .WithMessage("Use IClock.Now")
            .WithHelpUrl("https://wiki.contoso.com/SR0002");

        Diagnostic diagnostic = (await TestHost.DiagnoseAsync(rule, "public class C { public System.DateTime M() => System.DateTime.Now; }")).ShouldHaveSingleItem();

        diagnostic.Descriptor.Title.ToString(CultureInfo.InvariantCulture).ShouldBe("Don't use DateTime.Now");
        diagnostic.Descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Error);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe("Use IClock.Now (SR0002, SR0002-rule.yaml)");
        diagnostic.Descriptor.HelpLinkUri.ShouldBe("https://wiki.contoso.com/SR0002");
    }

    [Fact]
    public async Task Given_no_help_url_When_a_rule_an_invalid_rule_and_a_suggestion_are_reported_Then_each_links_to_its_docs_page()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002"))
            .WithRuleFile(@"C:\repo\.sagaro\rules\SR0004-bad.yaml", "id: SR0004\nseverity: loud\nmatch: System.DateTime.Now")
            .WithSource("Ext.cs", Snippets.IsBlankExtension)
            .WithSource("Code.cs", "public class C { public object N() => System.DateTime.Now; public bool M(string a) => string.IsNullOrWhiteSpace(a); }");

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync();

        const string Docs = "https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/";
        diagnostics.ToDictionary(d => d.Id, d => d.Descriptor.HelpLinkUri).ShouldBe(new Dictionary<string, string>
        {
            ["SR0002"] = Docs + "rule.md",
            ["SR9999"] = Docs + "SR9999.md",
            ["SR9000"] = Docs + "SR9000.md",
        }, ignoreOrder: true);
    }
}
