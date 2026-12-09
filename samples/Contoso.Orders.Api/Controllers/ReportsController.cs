using Microsoft.AspNetCore.Mvc;

namespace Contoso.Orders.Api.Controllers;

// SR0010 on purpose: this controller says neither [Authorize] nor [AllowAnonymous].
[ApiController]
[Route("reports")]
public sealed class ReportsController(ReportFormatter formatter) : ControllerBase
{
    [HttpGet("{customer}")]
    public string ForCustomer(string customer) => formatter.Format(customer);
}
