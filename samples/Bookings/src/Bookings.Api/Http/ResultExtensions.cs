using Bookings.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace Bookings.Api.Http;

/// <summary>Turns an expected failure into the matching problem response.</summary>
public static class ResultExtensions
{
    public static ActionResult ToProblem(this ControllerBase controller, Error error)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(error);

        int status = error.Kind switch
        {
            ErrorKind.Validation => StatusCodes.Status400BadRequest,
            ErrorKind.NotFound => StatusCodes.Status404NotFound,
            ErrorKind.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError,
        };

        return controller.Problem(title: error.Description, statusCode: status, type: error.Code);
    }
}
