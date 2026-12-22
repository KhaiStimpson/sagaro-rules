namespace Contoso.Storefront;

public sealed class Basket
{
    public DateTime CreatedAt() => DateTime.Now;                    // SR8900 (pack rule)

    public void Print(string item) => Console.WriteLine(item);      // SR8901 (pack rule, switched on by the repo)

    public HttpClient CreateClient() => new HttpClient();           // SR8902 (the repo's, not the pack's)

    public void Clear() => GC.Collect();                            // nothing: the repo switches SR8903 off
}
