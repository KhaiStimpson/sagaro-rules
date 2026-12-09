namespace Sagaro.Rules.Testing;

/// <summary>C# sources several tests share.</summary>
public static class Snippets
{
    public const string IsBlankNamespace = "Contoso.Extensions";

    /// <summary>A team wrapper around <c>string.IsNullOrWhiteSpace</c>, in <see cref="IsBlankNamespace"/>.</summary>
    public const string IsBlankExtension = """
        namespace Contoso.Extensions;
        public static class StringExtensions
        {
            public static bool IsBlank(this string? value) => string.IsNullOrWhiteSpace(value);
        }
        """;
}
