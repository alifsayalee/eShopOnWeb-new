using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.Infrastructure;
using Microsoft.eShopWeb.Infrastructure.Logging;
using Microsoft.eShopWeb.MaxioBillingTestApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

// Wire the Maxio services using the repo's own existing registration method (Infrastructure/ConfigureMaxioServices.cs)
// -- not reimplemented here. Maxio:BaseUrl in appsettings.json ("http://localhost:8080") is the explicit
// override that MaxioSettings.ResolveBaseUrl() honors verbatim, so every outbound call already targets the
// mock server without any extra redirect code in this project.
ConfigureMaxioServices.AddMaxioBillingServices(builder.Configuration, builder.Services);

// ConfigureMaxioServices also registers ISubscriptionService -> SubscriptionService (ApplicationCore), which
// needs IPublisher and IAppLogger<> to resolve -- neither is otherwise used by this test API (the controller
// below talks to IBillingClient directly), but both must be registered for the DI graph to build.
builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(ISubscriptionService).Assembly));
builder.Services.AddScoped(typeof(IAppLogger<>), typeof(LoggerAdapter<>));

var app = builder.Build();

app.UseMiddleware<BillingExceptionMiddleware>();
app.MapControllers();

app.Run();

public partial class Program { }
