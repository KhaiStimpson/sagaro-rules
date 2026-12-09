namespace Sagaro.Rules.Testing;

/// <summary>Realistic multi-project solutions for discovery tests.</summary>
public static class DiscoveryFixtures
{
    /// <summary>
    /// A small Contoso shop: a <c>Common</c> library with the prototype's <c>IsBlank()</c> (no nullability attribute),
    /// two domain projects and an API. What discovery should find:
    /// <list type="bullet">
    /// <item>3 direct <c>string.IsNullOrWhiteSpace</c> calls in 3 projects, and <c>IsBlank</c> missing <c>[NotNullWhen(false)]</c>;</item>
    /// <item><c>string.Empty</c> 14 times vs <c>""</c> 2 times (expression contexts only);</item>
    /// <item><c>.Any()</c> 5 times vs <c>.Count() &gt; 0</c> once; <c>DateTime.UtcNow</c> 4 times vs <c>DateTime.Now</c> once;</item>
    /// <item><c>Contoso.Orders.Domain</c> using EF Core in 1 of its 12 files, while <c>Contoso.Billing.Domain</c> never does.</item>
    /// </list>
    /// </summary>
    public static TestSolution Contoso()
    {
        return new TestSolution()
            .WithProject("Contoso.Common", p => p.WithSource("StringExtensions.cs", """
                namespace Contoso.Common;

                public static class StringExtensions
                {
                    public static bool IsBlank(this string? value) => string.IsNullOrWhiteSpace(value);
                }
                """))
            .WithProject("Contoso.Orders.Domain", OrdersDomain)
            .WithProject("Contoso.Billing.Domain", BillingDomain)
            .WithProject("Contoso.Orders.Api", p => p
                .References("Contoso.Common", "Contoso.Orders.Domain", "Contoso.Billing.Domain")
                .ReferencesAssembly(TestAssemblies.AspNetCore)
                .WithSource("OrdersController.cs", """
                    using System;
                    using System.Collections.Generic;
                    using System.Linq;
                    using Microsoft.AspNetCore.Mvc;

                    namespace Contoso.Orders.Api;

                    [ApiController]
                    public sealed class OrdersController : ControllerBase
                    {
                        public string Describe(string? name, IReadOnlyList<int> lines, IEnumerable<string> tags)
                        {
                            DateTime started = DateTime.UtcNow;
                            if (string.IsNullOrWhiteSpace(name))
                            {
                                return "";
                            }

                            bool hasLines = lines.Count() > 0;
                            bool hasTags = tags.Any() && tags.Any(t => t.Length > 0) && lines.Any();
                            string suffix = hasLines && hasTags ? name : string.Empty;
                            return name + suffix + (DateTime.UtcNow - started) + DateTime.Now;
                        }
                    }
                    """));
    }

    private static void OrdersDomain(TestProject p)
    {
        p.References("Contoso.Common")
            .ReferencesAssembly(TestAssemblies.EntityFrameworkCore)
            .WithSource("Order.cs", """
                using System;

                namespace Contoso.Orders.Domain;

                public sealed class Order
                {
                    public string Customer { get; set; } = string.Empty;

                    public string Reference { get; set; } = string.Empty;

                    public DateTime CreatedAt { get; } = DateTime.UtcNow;

                    public bool IsAnonymous => string.IsNullOrWhiteSpace(Customer);
                }
                """)
            .WithSource("OrderConfiguration.cs", """
                using Microsoft.EntityFrameworkCore;
                using Microsoft.EntityFrameworkCore.Metadata.Builders;

                namespace Contoso.Orders.Domain;

                public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
                {
                    public void Configure(EntityTypeBuilder<Order> builder) => builder.ToTable("Orders");
                }
                """);
        for (int i = 1; i <= 10; i++)
        {
            p.WithSource($"Entity{i}.cs", $$"""
                namespace Contoso.Orders.Domain;

                public sealed class Entity{{i}}
                {
                    public string Name { get; set; } = string.Empty;
                }
                """);
        }
    }

    private static void BillingDomain(TestProject p)
    {
        p.References("Contoso.Common")
            .WithSource("Invoice.cs", """
                using System;

                namespace Contoso.Billing.Domain;

                public sealed class Invoice
                {
                    public const string NoNumber = "";

                    public string Number { get; set; } = string.Empty;

                    public string Note { get; set; } = "";

                    public DateTime IssuedAt { get; } = DateTime.UtcNow;

                    [Obsolete("")]
                    public bool IsDraft(string number = "") => number switch
                    {
                        "" => true,
                        _ => string.IsNullOrWhiteSpace(Number),
                    };
                }
                """)
            .WithSource("InvoiceLines.cs", """
                using System.Collections.Generic;
                using System.Linq;

                namespace Contoso.Billing.Domain;

                public sealed class InvoiceLines
                {
                    private readonly List<decimal> _amounts = new();

                    public bool IsEmpty => !_amounts.Any();

                    public bool HasRefunds => _amounts.Any(a => a < 0);
                }
                """);
        for (int i = 1; i <= 8; i++)
        {
            p.WithSource($"Money{i}.cs", $$"""
                namespace Contoso.Billing.Domain;

                public readonly record struct Money{{i}}(decimal Amount);
                """);
        }
    }
}
