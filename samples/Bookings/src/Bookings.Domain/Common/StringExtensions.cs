using System.Diagnostics.CodeAnalysis;

namespace Bookings.Domain.Common;

public static class StringExtensions
{
    /// <summary>True when the string is null, empty or only white space. Use this instead of string.IsNullOrWhiteSpace (SR0010).</summary>
    public static bool IsBlank([NotNullWhen(false)] this string? value) => string.IsNullOrWhiteSpace(value);

    /// <summary>The trimmed string, or null when it is blank.</summary>
    public static string? TrimToNull(this string? value) => value.IsBlank() ? null : value.Trim();
}
