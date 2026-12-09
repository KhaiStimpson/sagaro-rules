using Bookings.Application.Abstractions;
using Bookings.Domain.Common;
using Bookings.Infrastructure.Payments;
using Bookings.Infrastructure.Persistence;
using Bookings.Infrastructure.Persistence.Repositories;
using Bookings.Infrastructure.Rates;
using Bookings.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookings.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBookingsInfrastructure(this IServiceCollection services, string connectionString, PaymentGatewayOptions payments)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(payments);

        services.AddDbContext<BookingsDbContext>(options => options.UseSqlite(connectionString));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<BookingsDbContext>());
        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<ISlotRepository, SlotRepository>();
        services.AddScoped<ITourRepository, TourRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<CurrencyRatesClient>();

        services.AddHttpClient<IPaymentGateway, PaymentGatewayClient>(client =>
        {
            client.BaseAddress = payments.BaseAddress;
            client.Timeout = payments.Timeout;
            client.DefaultRequestHeaders.Add("Authorization", "Bearer " + payments.ApiKey);
        });

        return services;
    }
}
