using Bookings.Api.Contracts;
using Bookings.Api.Http;
using Bookings.Application.Bookings;
using Bookings.Domain.Bookings;
using Bookings.Domain.Common;
using Bookings.Domain.Customers;
using Bookings.Domain.Tours;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookings.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/bookings")]
public sealed class BookingsController(CreateBookingHandler create, CancelBookingHandler cancel) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<Guid>> Create(CreateBookingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        Result<BookingId> result = await create.HandleAsync(
            new CreateBookingCommand(new CustomerId(request.CustomerId), new SlotId(request.SlotId), request.Seats),
            cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Create), new { id = result.Value.Value }, result.Value.Value)
            : this.ToProblem(result.Error);
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<CancelBookingResult>> Cancel(Guid id, CancelBookingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Console.WriteLine($"Cancelling booking {id}: {request.Reason}");

        Result<CancelBookingResult> result = await cancel.HandleAsync(new CancelBookingCommand(new BookingId(id), request.Reason), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }
}
