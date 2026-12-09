using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class ForbidRuleTests
{
    private static RuleBuilder NoEfInDomain() => A.Rule()
        .WithId("SR0011")
        .Forbidding("Microsoft.EntityFrameworkCore")
        .InProjects("Contoso.Domain");

    private static Task<ImmutableArray<Diagnostic>> DiagnoseAsync(string code, string assemblyName = "Contoso.Domain") => new TestHost()
        .WithAssemblyName(assemblyName)
        .WithReference(TestAssemblies.EntityFrameworkCore)
        .WithRule(NoEfInDomain())
        .WithSource("Code.cs", code)
        .DiagnosticsAsync(new SagaroRulesAnalyzer());

    private static string[] Texts(ImmutableArray<Diagnostic> diagnostics) =>
        [.. diagnostics.Select(d => d.Location.SourceTree!.ToString().Substring(d.Location.SourceSpan.Start, d.Location.SourceSpan.Length))];

    [Fact]
    public async Task Given_a_layer_rule_When_a_class_derives_from_a_forbidden_type_Then_the_message_names_the_project_namespace_and_type()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync("public class OrdersDb : Microsoft.EntityFrameworkCore.DbContext { }");

        Diagnostic diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe("Contoso.Domain must not use Microsoft.EntityFrameworkCore (DbContext). (SR0011, SR0011-rule.yaml)");
    }

    [Fact]
    public async Task Given_a_layer_rule_When_a_qualified_name_is_used_Then_it_is_reported_once_for_the_whole_name()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync("public class OrdersDb : Microsoft.EntityFrameworkCore.DbContext { }");

        Texts(diagnostics).ShouldBe(["Microsoft.EntityFrameworkCore.DbContext"]);
    }

    [Fact]
    public async Task Given_a_layer_rule_When_a_file_imports_and_uses_the_namespace_Then_the_using_and_each_use_are_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync("""
            using Microsoft.EntityFrameworkCore;
            public class Orders
            {
                private DbSet<Order>? _orders;
                public object Context(DbContext context) => typeof(DbContext);
            }
            public class Order { }
            """);

        Texts(diagnostics).ShouldBe(["Microsoft.EntityFrameworkCore", "DbSet<Order>", "DbContext", "DbContext"]);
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

        Texts(diagnostics).ShouldBe(["Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.QueryableExtensions.AsNoTracking", "AsNoTracking"]);
    }

    [Fact]
    public async Task Given_a_layer_rule_When_a_namespace_below_the_forbidden_one_is_used_Then_it_is_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync("""
            public class OrderMap
            {
                public void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<OrderMap> builder) => builder.ToTable("Orders");
            }
            """);

        Texts(diagnostics).ShouldBe(["Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<OrderMap>", "ToTable"]);
    }

    [Fact]
    public async Task Given_a_layer_rule_When_another_project_uses_the_namespace_Then_it_is_not_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync("public class OrdersDb : Microsoft.EntityFrameworkCore.DbContext { }", assemblyName: "Contoso.Data");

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
    public async Task Given_a_layer_rule_When_code_only_uses_a_local_of_a_forbidden_type_through_var_Then_only_the_explicit_uses_are_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseAsync("""
            public class Orders
            {
                public void M(Microsoft.EntityFrameworkCore.DbContext context)
                {
                    var same = context;
                    _ = same;
                }
            }
            """);

        Texts(diagnostics).ShouldBe(["Microsoft.EntityFrameworkCore.DbContext"]);
    }

    [Fact]
    public async Task Given_a_layer_rule_When_a_diagnostic_is_reported_Then_no_code_fix_is_offered()
    {
        TestHost host = new TestHost()
            .WithAssemblyName("Contoso.Domain")
            .WithReference(TestAssemblies.EntityFrameworkCore)
            .WithRule(NoEfInDomain())
            .WithSource("Code.cs", "public class OrdersDb : Microsoft.EntityFrameworkCore.DbContext { }");

        IReadOnlyList<string> titles = await host.FixTitlesAsync("Code.cs");

        titles.ShouldBeEmpty();
    }
}
