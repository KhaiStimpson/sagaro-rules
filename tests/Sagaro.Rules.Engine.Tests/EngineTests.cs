namespace Sagaro.Rules.Engine.Tests;

public class EngineTests
{
    private const string IsBlankRule = """
        id: SR0001
        title: Use IsBlank()
        severity: warning
        message: "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace"
        match: "string.IsNullOrWhiteSpace($value:string$)"
        replace: "$value$.IsBlank()"
        usings:
          - Contoso.Extensions
        """;

    private const string Extensions = """
        namespace Contoso.Extensions;
        public static class StringExtensions
        {
            public static bool IsBlank(this string? value) => string.IsNullOrWhiteSpace(value);
        }
        """;

    [Fact]
    public async Task Matches_every_call_form_semantically_but_not_lookalikes()
    {
        var host = new TestHost()
            .Rule(@"C:\repo\.sagaro\rules\SR0001-is-blank.yaml", IsBlankRule)
            .Source("Ext.cs", Extensions)
            .Source("Code.cs", """
                using System;
                using static System.String;
                using Str = System.String;
                public class C
                {
                    public void M(string a, string? b)
                    {
                        _ = string.IsNullOrWhiteSpace(a);        // 1
                        _ = String.IsNullOrWhiteSpace(b);        // 2
                        _ = System.String.IsNullOrWhiteSpace(a); // 3
                        _ = IsNullOrWhiteSpace(a);               // 4 (using static)
                        _ = Str.IsNullOrWhiteSpace(a);           // 5 (alias)
                        _ = Fake.IsNullOrWhiteSpace(a);          // not a match: different symbol
                        _ = string.IsNullOrEmpty(a);             // not a match: different name
                    }
                }
                static class Fake { public static bool IsNullOrWhiteSpace(string s) => false; }
                """);

        var diags = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).Where(d => d.Id == "SR0001").ToList();

        Assert.Equal(5, diags.Count);
        Assert.All(diags, d => Assert.EndsWith("Code.cs", d.Location.SourceTree!.FilePath)); // wrapper itself is skipped
        Assert.Contains("Use a.IsBlank() instead", diags[0].GetMessage());
    }

    [Fact]
    public async Task Code_fix_rewrites_and_adds_using_once()
    {
        var host = new TestHost()
            .Rule(@"C:\repo\.sagaro\rules\SR0001-is-blank.yaml", IsBlankRule)
            .Source("Ext.cs", Extensions)
            .Source("Code.cs", """
                public class C
                {
                    public bool M(string a, string? b, string? c) =>
                        string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b ?? c);
                }
                """);

        var fixedCode = await host.FixAllAsync("Code.cs");

        Assert.Contains("a.IsBlank() || (b ?? c).IsBlank()", fixedCode);
        Assert.Equal(1, fixedCode.Split("using Contoso.Extensions;").Length - 1);
    }

    [Fact]
    public async Task Fix_all_rewrites_every_match_in_one_pass()
    {
        // Regression: the built-in BatchFixer dropped one of three fixes because each added the same using.
        var host = new TestHost()
            .Rule(@"C:\repo\.sagaro\rules\SR0001-is-blank.yaml", IsBlankRule)
            .Source("Ext.cs", Extensions)
            .Source("Code.cs", """
                namespace App;
                public class C
                {
                    public bool A(string a) => string.IsNullOrWhiteSpace(a);
                    public bool B(string? b) => System.String.IsNullOrWhiteSpace(b);
                    public bool D(string? t) => string.IsNullOrWhiteSpace(t?.Trim() ?? "");
                }
                """);

        var fixedCode = await host.FixAllInDocumentAsync("Code.cs", "SR0001");

        Assert.DoesNotContain("IsNullOrWhiteSpace", fixedCode);
        Assert.Contains("(t?.Trim() ?? \"\").IsBlank()", fixedCode);
        Assert.Equal(1, fixedCode.Split("using Contoso.Extensions;").Length - 1);
    }

    [Fact]
    public async Task Project_rule_overrides_repo_rule_with_same_id()
    {
        var host = new TestHost()
            .Rule(@"C:\repo\.sagaro\rules\SR0002-now.yaml", """
                id: SR0002
                title: No DateTime.Now
                severity: warning
                match: System.DateTime.Now
                """)
            .Rule(@"C:\repo\src\Test\.sagaro\rules\SR0002-now.yaml", """
                id: SR0002
                title: No DateTime.Now (stricter here)
                severity: error
                match: System.DateTime.Now
                """)
            .Source("Code.cs", "public class C { public System.DateTime M() => System.DateTime.Now; }");

        var diag = Assert.Single(await host.DiagnosticsAsync(new SagaroRulesAnalyzer()));
        Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diag.Severity);
        Assert.Contains("stricter here", diag.GetMessage());
    }

    [Fact]
    public async Task Ban_rules_match_constructors_and_properties()
    {
        var host = new TestHost()
            .Rule(@"C:\repo\.sagaro\rules\SR0003-http.yaml", "id: SR0003\nseverity: error\nmatch: new System.Net.Http.HttpClient()")
            .Rule(@"C:\repo\.sagaro\rules\SR0002-now.yaml", "id: SR0002\nmatch: System.DateTime.Now")
            .Source("Code.cs", """
                using System.Net.Http;
                using static System.DateTime;
                public class C
                {
                    public object M() => new HttpClient();
                    public object N() => Now;
                    public object O() => System.DateTime.UtcNow;
                }
                """);

        var ids = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).Select(d => d.Id).ToList();
        Assert.Equal(["SR0003", "SR0002"], ids);
    }

    [Fact]
    public async Task Discovery_suggests_rule_for_unused_wrapper()
    {
        var host = new TestHost()
            .Source("Ext.cs", Extensions)
            .Source("Code.cs", "public class C { public bool M(string a) => string.IsNullOrWhiteSpace(a) && string.IsNullOrWhiteSpace(a + a); }");

        var diag = Assert.Single(await host.DiagnosticsAsync(new Discovery.DiscoveryAnalyzer()));
        Assert.Equal("SR9000", diag.Id);
        Assert.Contains("2 call sites", diag.GetMessage());
        Assert.Equal("string.IsNullOrWhiteSpace($value:string$)", diag.Properties[Discovery.DiscoveryAnalyzer.PropMatch]);
        Assert.Equal("$value$.IsBlank()", diag.Properties[Discovery.DiscoveryAnalyzer.PropReplace]);
    }

    [Fact]
    public async Task Invalid_rule_reports_config_error()
    {
        var host = new TestHost()
            .Rule(@"C:\repo\.sagaro\rules\SR0004-bad.yaml", "id: SR0004\nmatch: if (x) { }")
            .Source("Code.cs", "public class C { }");

        var diag = Assert.Single(await host.DiagnosticsAsync(new SagaroRulesAnalyzer()));
        Assert.Equal("SR9999", diag.Id);
    }
}
