using System.Security.Cryptography;
using System.Text;
using Bookings.Api.Contracts;
using Bookings.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace Bookings.Api.Controllers;

/// <summary>The card processor calls this when a charge settles or is disputed. It signs each call.</summary>
[ApiController]
[Route("api/webhooks/payments")]
public sealed partial class PaymentWebhooksController(IConfiguration configuration, ILogger<PaymentWebhooksController> logger) : ControllerBase
{
    [HttpPost]
    public IActionResult Receive(PaymentWebhookRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        string? secret = configuration["PaymentGateway:WebhookSecret"];
        if (secret.IsBlank() || !IsSigned(request, secret))
        {
            return Unauthorized();
        }

        LogWebhook(logger, request.EventType, request.ChargeId);
        if (string.Equals(request.EventType, "charge.disputed", StringComparison.OrdinalIgnoreCase))
        {
            LogDispute(logger, request.ChargeId);
        }

        return Ok();
    }

    private static bool IsSigned(PaymentWebhookRequest request, string secret)
    {
        byte[] expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(request.EventType + "." + request.ChargeId));
        byte[] actual;
        try
        {
            actual = Convert.FromHexString(request.Signature);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Payment webhook {EventType} for charge {ChargeId}")]
    private static partial void LogWebhook(ILogger logger, string eventType, string chargeId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Charge {ChargeId} is disputed; the booking stays confirmed until finance reviews it")]
    private static partial void LogDispute(ILogger logger, string chargeId);
}
