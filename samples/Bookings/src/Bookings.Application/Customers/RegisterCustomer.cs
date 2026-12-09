using Bookings.Application.Abstractions;
using Bookings.Domain.Common;
using Bookings.Domain.Customers;
using Microsoft.Extensions.Logging;

namespace Bookings.Application.Customers;

public sealed record RegisterCustomerCommand(string Name, string Email, string? Phone);

public sealed partial class RegisterCustomerHandler(
    ICustomerRepository customers,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<RegisterCustomerHandler> logger)
{
    public async Task<Result<CustomerId>> HandleAsync(RegisterCustomerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        Result<EmailAddress> email = EmailAddress.Create(command.Email);
        if (email.IsFailure)
        {
            return email.Error;
        }

        if (await customers.EmailExistsAsync(email.Value, cancellationToken))
        {
            return Error.Conflict("customer.email_taken", "That email address already has an account.");
        }

        Result<Customer> registered = Customer.Register(command.Name, email.Value, clock);
        if (registered.IsFailure)
        {
            return registered.Error;
        }

        Customer customer = registered.Value;
        if (!string.IsNullOrWhiteSpace(command.Phone))
        {
            customer.ChangeContactDetails(customer.Email, command.Phone);
        }

        customers.Add(customer);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        LogRegistered(logger, customer.Id);
        return customer.Id;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Customer {CustomerId} registered")]
    private static partial void LogRegistered(ILogger logger, CustomerId customerId);
}
