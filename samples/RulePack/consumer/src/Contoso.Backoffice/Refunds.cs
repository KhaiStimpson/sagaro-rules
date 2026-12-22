namespace Contoso.Backoffice;

public sealed class Refunds
{
    public HttpClient CreateClient() => new HttpClient();           // SR8902 (the project's, not the repo's or the pack's)
}
