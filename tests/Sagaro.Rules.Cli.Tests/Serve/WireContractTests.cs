using System.Reflection;
using System.Text;
using System.Text.Json;
using Sagaro.Rules.Cli.Serve.Protocol;

namespace Sagaro.Rules.Cli.Tests.Serve;

/// <summary>
/// The editors ship separately from the server, so the JSON shapes in docs/protocol.md can't drift. If a change here is
/// intended, update docs/protocol.md, the webview's types.ts and Recorded/wire-contract.txt together.
/// </summary>
public sealed class WireContractTests
{
    private static readonly NullabilityInfoContext Nullability = new();

    [Fact]
    public void Given_the_protocol_types_When_described_Then_they_match_the_recorded_contract()
    {
        string recorded = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Recorded", "wire-contract.txt")).ReplaceLineEndings("\n");

        Describe().ShouldBe(recorded);
    }

    private static string Describe()
    {
        StringBuilder text = new();
        IEnumerable<Type> types = typeof(InitializeParams).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(InitializeParams).Namespace && !t.IsNested && !(t.IsAbstract && t.IsSealed))
            .OrderBy(t => t.Name, StringComparer.Ordinal);
        foreach (Type type in types)
        {
            text.Append(type.Name).Append('\n');
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                bool optional = Nullability.Create(property).ReadState == NullabilityState.Nullable;
                text.Append("  ").Append(JsonNamingPolicy.CamelCase.ConvertName(property.Name)).Append(": ").Append(NameOf(property.PropertyType)).Append(optional ? "?" : "").Append('\n');
            }
        }

        return text.ToString();
    }

    private static string NameOf(Type type)
    {
        Type actual = Nullable.GetUnderlyingType(type) ?? type;
        return actual.IsGenericType
            ? $"{actual.Name[..actual.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", actual.GetGenericArguments().Select(NameOf))}>"
            : actual.Name;
    }
}
