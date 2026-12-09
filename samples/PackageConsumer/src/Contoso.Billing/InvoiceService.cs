namespace Contoso.Billing;

public sealed class InvoiceService
{
    public DateTime IssueDate() => DateTime.Now;                    // SR0100 (repo rule)

    public void Print(string invoiceId) => Console.WriteLine(invoiceId); // SR0101 (project override)

    public HttpClient CreateClient() => new HttpClient();           // SR0102 (project-only rule)
}
