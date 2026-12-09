using Bookings.Application.Abstractions;
using Bookings.Domain.Tours;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookings.Api.Controllers;

[ApiController]
[Authorize(Policy = "staff")]
[Route("api/admin/tours")]
public sealed class AdminToursController(ITourRepository tours, IUnitOfWork unitOfWork) : ControllerBase
{
    [HttpPost("{id:guid}/retire")]
    public async Task<IActionResult> Retire(Guid id, CancellationToken cancellationToken)
    {
        Tour? tour = await tours.FindAsync(new TourId(id), cancellationToken);
        if (tour is null)
        {
            return NotFound();
        }

        tour.Retire();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
