namespace Shop.Core.Customers;

public static class CustomerNames
{
    public static string First(string? name) => name ?? string.Empty;

    public static string Last(string? name) => name ?? string.Empty;

    public static string Middle(string? name) => name ?? string.Empty;

    public static string Title(string? name) => name ?? string.Empty;

    public static string Suffix(string? name) => name ?? string.Empty;

    public static string Nickname(string? name) => name ?? string.Empty;

    public static string Initials(string? name) => name ?? "";
}
