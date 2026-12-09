using Bookings.Application.Bookings;
using Bookings.Application.Customers;
using Bookings.Application.Slots;
using Microsoft.Extensions.DependencyInjection;

namespace Bookings.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddBookingsApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<CreateBookingHandler>();
        services.AddScoped<CancelBookingHandler>();
        services.AddScoped<GetCustomerBookingsHandler>();
        services.AddScoped<RegisterCustomerHandler>();
        services.AddScoped<SlotAvailabilityService>();
        return services;
    }
}
