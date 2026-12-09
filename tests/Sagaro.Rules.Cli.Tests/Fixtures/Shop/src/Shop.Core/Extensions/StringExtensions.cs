using System.Diagnostics.CodeAnalysis;

namespace Shop.Core.Extensions;

public static class StringExtensions
{
    public static bool IsBlank([NotNullWhen(false)] this string? value) => string.IsNullOrWhiteSpace(value);
}
