using Bookings.Domain.Common;

namespace Bookings.Domain.Customers;

public sealed record EmailAddress
{
    private EmailAddress(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<EmailAddress> Create(string? value)
    {
        if (value.IsBlank())
        {
            return CustomerErrors.EmailInvalid;
        }

        string trimmed = value.Trim();
        int at = trimmed.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at == trimmed.Length - 1)
        {
            return CustomerErrors.EmailInvalid;
        }

        return new EmailAddress(trimmed.ToLowerInvariant());
    }

    public override string ToString() => Value;
}
