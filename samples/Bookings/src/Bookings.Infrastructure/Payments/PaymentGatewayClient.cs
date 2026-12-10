using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Bookings.Application.Abstractions;
using Bookings.Domain.Common;
using Microsoft.Extensions.Logging;

namespace Bookings.Infrastructure.Payments;

public sealed class PaymentGatewayOptions
{
    public const string SectionName = "PaymentGateway";

    public Uri BaseAddress { get; set; } = new("https://api.payments.example.com/");

    public string ApiKey { get; set; } = string.Empty;

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(20);
}

/// <summary>Typed client for the card processor. Registered with AddHttpClient, so the factory owns the handler.</summary>
internal sealed partial class PaymentGatewayClient(HttpClient http, ILogger<PaymentGatewayClient> logger) : IPaymentGateway
{
    public async Task<ChargeOutcome> ChargeAsync(ChargeRequest request, CancellationToken cancellationToken)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));

        ChargeBody body = new(request.BookingId.ToString(), request.Amount.Amount, request.Amount.Currency, request.CustomerEmail);
        using HttpResponseMessage response = await http.PostAsJsonAsync("v2/charges", body, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            LogGatewayError(logger, (int)response.StatusCode, request.BookingId.ToString());
            return new ChargeOutcome(false, null, "The payment provider is unavailable. Try again shortly.");
        }

        ChargeResponse? charge = await response.Content.ReadFromJsonAsync<ChargeResponse>(cancellationToken);
        if (charge is null)
        {
            return new ChargeOutcome(false, null, "The payment provider sent an empty response.");
        }

        // The provider's own field is called "result": "approved" | "declined" | "review".
        return string.Equals(charge.Result, "approved", StringComparison.OrdinalIgnoreCase)
            ? new ChargeOutcome(true, charge.Id, null)
            : new ChargeOutcome(false, null, charge.DeclineMessage.TrimToNull() ?? "The card was declined.");
    }

    public async Task RefundAsync(string paymentReference, Money amount, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(paymentReference);
        ArgumentNullException.ThrowIfNull(amount);

        using HttpResponseMessage response = await http.PostAsJsonAsync($"v2/charges/{paymentReference}/refunds", new { amount = amount.Amount }, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Payment gateway returned {StatusCode} for booking {BookingId}")]
    private static partial void LogGatewayError(ILogger logger, int statusCode, string bookingId);

    private sealed record ChargeBody(
        [property: JsonPropertyName("reference")] string Reference,
        [property: JsonPropertyName("amount")] decimal Amount,
        [property: JsonPropertyName("currency")] string Currency,
        [property: JsonPropertyName("email")] string Email);

    private sealed record ChargeResponse(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("result")] string Result,
        [property: JsonPropertyName("decline_message")] string? DeclineMessage);
}
