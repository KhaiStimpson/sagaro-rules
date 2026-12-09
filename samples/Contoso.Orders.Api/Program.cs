using Contoso.Orders;
using Contoso.Orders.Api;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddAuthorization();
builder.Services.AddSingleton<OrderService>();
builder.Services.AddSingleton<ReportFormatter>();

WebApplication app = builder.Build();
app.UseAuthorization();
app.MapControllers();
app.Run();
