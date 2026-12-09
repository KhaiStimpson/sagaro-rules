namespace Bookings.Api.Contracts;

public sealed record CreateBookingRequest(Guid CustomerId, Guid SlotId, int Seats);

public sealed record CancelBookingRequest(string? Reason);

public sealed record RegisterCustomerRequest(string Name, string Email, string? Phone);

public sealed record PaymentWebhookRequest(string EventType, string ChargeId, string? BookingReference, string Signature);
