namespace Contoso.Orders.Api;

public sealed class ReportFormatter
{
    public string Format(string? customer)
    {
        // SR0011 on purpose: the old null check that ArgumentNullException.ThrowIfNull replaces.
        if (customer == null) throw new ArgumentNullException(nameof(customer));

        return $"Report for {customer}";
    }
}
