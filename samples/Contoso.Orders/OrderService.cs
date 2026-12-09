namespace Contoso.Orders;

public sealed record Order(string CustomerName, string Reference, DateTime CreatedAt);

public sealed class OrderService
{
    public Order Create(string customerName, string? reference)
    {
        if (string.IsNullOrWhiteSpace(customerName))
            throw new ArgumentException("Customer name is required", nameof(customerName));

        if (String.IsNullOrWhiteSpace(reference))
            reference = Guid.NewGuid().ToString("N");

        return new Order(customerName.Trim(), reference, DateTime.Now);
    }

    public async Task<string> LookupAsync(string trackingCode)
    {
        if (System.String.IsNullOrWhiteSpace(trackingCode?.Trim() ?? ""))
            return "unknown";

        using var client = new HttpClient();
        return await client.GetStringAsync($"https://tracking.example/{trackingCode}");
    }
}
