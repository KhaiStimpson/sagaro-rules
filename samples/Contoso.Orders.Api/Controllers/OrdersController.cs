using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Contoso.Orders.Api.Controllers;

public sealed record CreateOrderRequest(string CustomerName, string? Reference);

[ApiController]
[Route("orders")]
[Authorize]
public sealed class OrdersController(OrderService orders) : ControllerBase
{
    [HttpPost]
    public ActionResult<Order> Create(CreateOrderRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return orders.Create(request.CustomerName, request.Reference);
    }
}
