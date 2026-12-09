using static System.String;

namespace Contoso.Orders;

public static class CustomerValidator
{
    public static IEnumerable<string> Validate(string? email, string? phone)
    {
        if (IsNullOrWhiteSpace(email)) yield return "Email is required";
        if (IsNullOrWhiteSpace(phone)) yield return "Phone is required";

        // Not a match: a different IsNullOrWhiteSpace that happens to share the name.
        if (Legacy.IsNullOrWhiteSpace(phone)) yield return "Legacy check failed";
    }
}

internal static class Legacy
{
    public static bool IsNullOrWhiteSpace(string? s) => s is null;
}
