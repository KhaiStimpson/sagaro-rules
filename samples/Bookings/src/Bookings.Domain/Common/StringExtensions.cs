using System.Diagnostics.CodeAnalysis;

namespace Bookings.Domain.Common;

public static class StringExtensions
{
    /// <summary>True when the string is null, empty or only white space. Use this instead of string.IsNullOrWhiteSpace (SR0010).</summary>
    public static bool IsBlank([NotNullWhen(false)] this string? value) => string.IsNullOrWhiteSpace(value);

    /// <summary>Ordinal, case-insensitive equality: codes, currencies, provider values.</summary>
    public static bool EqualsIgnoreCase(this string? value, string? other) => string.Equals(value, other, StringComparison.OrdinalIgnoreCase);

    /// <summary>The trimmed string, or null when it is blank.</summary>
    public static string? TrimToNull(this string? value) => value.IsBlank() ? null : value.Trim();
}
