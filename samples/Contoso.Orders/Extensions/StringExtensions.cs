using System.Diagnostics.CodeAnalysis;

namespace Contoso.Orders.Extensions;

public static class StringExtensions
{
    /// <summary>Our team's helper. Discovery notices people still bypass it.</summary>
    public static bool IsBlank([NotNullWhen(false)] this string? value) => string.IsNullOrWhiteSpace(value);
}
