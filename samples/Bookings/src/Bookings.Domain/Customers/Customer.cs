using Bookings.Domain.Common;

namespace Bookings.Domain.Customers;

public readonly record struct CustomerId(Guid Value)
{
    public static CustomerId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

public sealed class Customer
{
    private Customer(CustomerId id, string name, EmailAddress email, DateTimeOffset registeredAt)
    {
        Id = id;
        Name = name;
        Email = email;
        RegisteredAt = registeredAt;
    }

    public CustomerId Id { get; }

    public string Name { get; private set; }

    public EmailAddress Email { get; private set; }

    public string? Phone { get; private set; }

    public DateTimeOffset RegisteredAt { get; }

    public static Result<Customer> Register(string name, EmailAddress email, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(clock);

        if (name.IsBlank())
        {
            return CustomerErrors.NameRequired;
        }

        return new Customer(CustomerId.New(), name.Trim(), email, clock.UtcNow);
    }

    public Result Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Result.Failure(CustomerErrors.NameRequired);
        }

        Name = name.Trim();
        return Result.Success();
    }

    public void ChangeContactDetails(EmailAddress email, string? phone)
    {
        ArgumentNullException.ThrowIfNull(email);
        Email = email;
        Phone = phone.TrimToNull();
    }
}

public static class CustomerErrors
{
    public static readonly Error NameRequired = Error.Validation("customer.name_required", "A customer needs a name.");

    public static readonly Error EmailInvalid = Error.Validation("customer.email_invalid", "That doesn't look like an email address.");

    public static Error NotFound(CustomerId id) => Error.NotFound("customer.not_found", $"No customer {id}.");
}
