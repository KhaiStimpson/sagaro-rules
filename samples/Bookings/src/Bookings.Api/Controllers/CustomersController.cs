using Bookings.Api.Contracts;
using Bookings.Api.Http;
using Bookings.Application.Bookings;
using Bookings.Application.Customers;
using Bookings.Domain.Common;
using Bookings.Domain.Customers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookings.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/customers")]
public sealed class CustomersController(RegisterCustomerHandler register, GetCustomerBookingsHandler bookings) : ControllerBase
{
    [HttpPost]
    [AllowAnonymous]
    public async Task<ActionResult<Guid>> Register(RegisterCustomerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        Result<CustomerId> result = await register.HandleAsync(new RegisterCustomerCommand(request.Name, request.Email, request.Phone), cancellationToken);
        return result.IsSuccess ? Ok(result.Value.Value) : this.ToProblem(result.Error);
    }

    [HttpGet("{id:guid}/bookings")]
    public async Task<ActionResult<IReadOnlyList<BookingSummary>>> Bookings(Guid id, [FromQuery] bool includeCancelled, CancellationToken cancellationToken)
    {
        Result<IReadOnlyList<BookingSummary>> result = await bookings.HandleAsync(new CustomerId(id), includeCancelled, cancellationToken);
        if (result.IsFailure)
        {
            return this.ToProblem(result.Error);
        }

        return result.Value.Count() > 0 ? Ok(result.Value) : NoContent();
    }
}
