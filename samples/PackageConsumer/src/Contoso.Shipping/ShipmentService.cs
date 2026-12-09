namespace Contoso.Shipping;

public sealed class ShipmentService
{
    public DateTime DispatchDate() => DateTime.Now;                 // SR0100 (repo rule)

    public void Print(string shipmentId) => Console.WriteLine(shipmentId); // SR0101 (repo rule, not Billing's)

    public HttpClient CreateClient() => new HttpClient();           // nothing: SR0102 is Billing's project rule
}
