using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class ForbidRuleTests
{
    private const string DerivesFromDbContext = "public class OrdersDb : Microsoft.EntityFrameworkCore.DbContext { }";

    private static RuleBuilder NoEfInDomain() => A.Rule()
        .WithId("SR0011")
        .Forbidding("Microsoft.EntityFrameworkCore")
        .InProjects("Contoso.Domain");

    private static TestHost HostWith(string code) => new TestHost()
        .WithAssemblyName("Contoso.Domain")
        .WithReference(TestAssemblies.EntityFrameworkCore)
        .WithRule(NoEfInDomain())
        .WithSource("Code.cs", code);

    [Fact]
    public async Task Given_a_layer_rule_When_a_class_derives_from_a_forbidden_type_Then_its_whole_name_is_reported_once_with_the_project_namespace_and_type()
    {
        ImmutableArray<Diagnostic> diagnostics = await HostWith(DerivesFromDbContext).DiagnosticsAsync(new SagaroRulesAnalyzer());

        TestHost.ReportedCode(diagnostics).ShouldBe(["Microsoft.EntityFrameworkCore.DbContext"]);
        diagnostics[0].GetMessage(CultureInfo.InvariantCulture).ShouldBe("Contoso.Domain must not use Microsoft.EntityFrameworkCore (DbContext). (SR0011, SR0011-rule.yaml)");
    }

    [Theory]
    [InlineData("the using and each use", """
        using Microsoft.EntityFrameworkCore;
        public class Orders
        {
            private DbSet<Order>? _orders;
            public object Context(DbContext context) => typeof(DbContext);
        }
        public class Order { }
        """, "Microsoft.EntityFrameworkCore", "DbSet<Order>", "DbContext", "DbContext")]
    [InlineData("a namespace below the forbidden one", """
        public class OrderMap
        {
            public void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<OrderMap> builder) => builder.ToTable("Orders");
        }
        """, "Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<OrderMap>", "ToTable")]
    [InlineData("explicit uses, not a local through var", """
        public class Orders
        {
            public void M(Microsoft.EntityFrameworkCore.DbContext context)
            {
                var same = context;
                _ = same;
            }
        }
        """, "Microsoft.EntityFrameworkCore.DbContext")]
    public async Task Given_a_layer_rule_When_code_uses_the_namespace_Then_each_explicit_use_is_reported(string scenario, string code, params string[] reported)
    {
        ImmutableArray<Diagnostic> diagnostics = await HostWith(code).DiagnosticsAsync(new SagaroRulesAnalyzer());

        TestHost.ReportedCode(diagnostics).ShouldBe(reported, scenario);
    }

    [Fact]
    public async Task Given_a_layer_rule_When_code_calls_an_extension_method_from_the_namespace_Then_the_call_is_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await new TestHost()
            .WithAssemblyName("Contoso.Domain")
            .WithReference(TestAssemblies.Compile("Contoso.EfExtensions", """
                namespace Microsoft.EntityFrameworkCore
                {
                    public static class QueryableExtensions
                    {
                        public static System.Linq.IQueryable<T> AsNoTracking<T>(this System.Linq.IQueryable<T> source) => source;
                    }
                }
                """))
            .WithRule(NoEfInDomain())
            .WithSource("Code.cs", """
                using System.Linq;
                using Microsoft.EntityFrameworkCore;
                public class Orders
                {
                    public IQueryable<int> All(IQueryable<int> q) => Microsoft.EntityFrameworkCore.QueryableExtensions.AsNoTracking(q).Where(x => x > 0);
                    public IQueryable<int> Some(IQueryable<int> q) => q.AsNoTracking();
                }
                """)
            .DiagnosticsAsync(new SagaroRulesAnalyzer());

        TestHost.ReportedCode(diagnostics).ShouldBe(["Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.QueryableExtensions.AsNoTracking", "AsNoTracking"]);
    }

    [Fact]
    public async Task Given_a_layer_rule_When_another_project_uses_the_namespace_Then_it_is_not_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await HostWith(DerivesFromDbContext).WithAssemblyName("Contoso.Data").DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_layer_rule_When_code_uses_a_namespace_that_only_starts_with_the_same_text_Then_it_is_not_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await new TestHost()
            .WithAssemblyName("Contoso.Domain")
            .WithReference(TestAssemblies.Compile("Contoso.EfLookalike", "namespace Microsoft.EntityFrameworkCoreTools { public class Helper { } }"))
            .WithRule(NoEfInDomain())
            .WithSource("Code.cs", "public class C { public Microsoft.EntityFrameworkCoreTools.Helper? H; }")
            .DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_layer_rule_When_a_diagnostic_is_reported_Then_no_code_fix_is_offered()
    {
        IReadOnlyList<string> titles = await HostWith(DerivesFromDbContext).FixTitlesAsync("Code.cs");

        titles.ShouldBeEmpty();
    }
}
