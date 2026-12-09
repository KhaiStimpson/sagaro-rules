namespace Shop.Core.Customers;

public sealed class CustomerValidator
{
    public bool IsValid(string? name, string? email)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(email);
    }

    public DateTime Stamp() => DateTime.Now;
}
