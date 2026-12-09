using System.Globalization;
using Bookings.Api.Http;
using Bookings.Application.Slots;
using Bookings.Domain.Common;
using Bookings.Domain.Tours;
using Bookings.Infrastructure.Rates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookings.Api.Controllers;

/// <summary>Public availability for the tour pages. No sign-in needed to look.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/tours/{tourId:guid}/slots")]
public sealed class SlotsController(SlotAvailabilityService availability, CurrencyRatesClient rates) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SlotAvailability>>> Get(Guid tourId, [FromQuery] int seats = 1, CancellationToken cancellationToken = default)
    {
        Result<IReadOnlyList<SlotAvailability>> result = await availability.ForTourAsync(new TourId(tourId), seats, cancellationToken);
        if (result.IsFailure)
        {
            return this.ToProblem(result.Error);
        }

        Response.Headers.LastModified = DateTime.Now.ToString("R", CultureInfo.InvariantCulture);
        return Ok(result.Value);
    }

    [HttpGet("rate")]
    public ActionResult<decimal> Rate([FromQuery] string currency = "AUD") => Ok(rates.GetRate("AUD", currency));
}
