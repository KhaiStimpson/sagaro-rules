using Bookings.Domain.Bookings;
using Bookings.Domain.Common;

namespace Bookings.Application.Abstractions;

public sealed record ChargeRequest(BookingId BookingId, Money Amount, string CustomerEmail);

public sealed record ChargeOutcome(bool Approved, string? Reference, string? DeclineReason);

public interface IPaymentGateway
{
    Task<ChargeOutcome> ChargeAsync(ChargeRequest request, CancellationToken cancellationToken);

    Task RefundAsync(string paymentReference, Money amount, CancellationToken cancellationToken);
}

public interface INotificationSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken);
}
