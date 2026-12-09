namespace Shop.Web;

public sealed class OrderClient
{
    public HttpClient Create() => new HttpClient();

    public string Describe(string? customer)
    {
        if (string.IsNullOrWhiteSpace(customer))
        {
            return "unknown";
        }

        return customer + " at " + DateTime.Now;
    }
}
