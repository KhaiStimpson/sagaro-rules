using Bookings.Application;
using Bookings.Infrastructure;
using Bookings.Infrastructure.Payments;
using Microsoft.AspNetCore.Authentication;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

PaymentGatewayOptions payments = builder.Configuration.GetSection(PaymentGatewayOptions.SectionName).Get<PaymentGatewayOptions>() ?? new PaymentGatewayOptions();
string connectionString = builder.Configuration.GetConnectionString("Bookings") ?? "Data Source=bookings.db";

builder.Services.AddBookingsApplication();
builder.Services.AddBookingsInfrastructure(connectionString, payments);
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddAuthentication("Bearer").AddScheme<AuthenticationSchemeOptions, NoOpAuthenticationHandler>("Bearer", _ => { });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("staff", policy => policy.RequireRole("staff"));

WebApplication app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

/// <summary>Stand-in so the sample runs without an identity provider. The real app uses JWT bearer.</summary>
internal sealed class NoOpAuthenticationHandler(
    Microsoft.Extensions.Options.IOptionsMonitor<AuthenticationSchemeOptions> options,
    Microsoft.Extensions.Logging.ILoggerFactory logger,
    System.Text.Encodings.Web.UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
}
