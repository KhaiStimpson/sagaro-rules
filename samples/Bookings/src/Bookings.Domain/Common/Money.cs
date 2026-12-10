using Microsoft.EntityFrameworkCore;

namespace Bookings.Domain.Common;

/// <summary>An amount in a currency. Amounts in different currencies never mix.</summary>
[Owned]
public sealed record Money(decimal Amount, string Currency)
{
    public static Money Zero(string currency) => new(0m, currency);

    public Money Add(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!other.Currency.EqualsIgnoreCase(Currency))
        {
            throw new ArgumentException($"Can't add {other.Currency} to {Currency}.", nameof(other));
        }

        return this with { Amount = Amount + other.Amount };
    }

    public Money Multiply(int quantity) => this with { Amount = Amount * quantity };

    public override string ToString() => $"{Amount:0.00} {Currency}";
}
