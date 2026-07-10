using MaxioAdvancedBilling;
using MaxioAdvancedBilling.Core.Authentication.Basic;
using MaxioAdvancedBilling.Servers;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.Services;
using Microsoft.eShopWeb.Infrastructure.Configuration;
using Microsoft.eShopWeb.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.eShopWeb.Infrastructure;

/// <summary>
/// Wires the subscription feature's ApplicationCore services and its single Infrastructure billing
/// client (mirrors <see cref="Dependencies.ConfigureServices"/> — called identically from both hosts'
/// composition roots, per plan.md §2.1, so the Maxio client is configured exactly once per host).
/// </summary>
public static class ConfigureMaxioServices
{
    public static void AddMaxioBillingServices(IConfiguration configuration, IServiceCollection services)
    {
        var maxioSection = configuration.GetSection("Maxio");
        var maxioSettings = maxioSection.Get<MaxioSettings>() ?? new MaxioSettings();
        var catalogOptions = maxioSection.Get<SubscriptionCatalogOptions>() ?? new SubscriptionCatalogOptions();

        services.AddSingleton(maxioSettings);
        services.AddSingleton(catalogOptions);

        services.AddMaxioAdvancedBillingClient(options =>
        {
            options.BasicAuth = new BasicAuthCredentials { Username = maxioSettings.ApiKey, Password = "x" };
            options.Environment = maxioSettings.IsEuRegion ? ServerEnvironment.Eu : ServerEnvironment.Us;

            // The one place the outbound target server is resolved (plan.md §2.3/§4.3): an explicit
            // Maxio:BaseUrl wins verbatim; otherwise MaxioSettings derives the Subdomain+region host.
            // Site is left empty deliberately: the resolved URL is already a complete host, so the
            // SDK's {site} template substitution (a no-op when the token isn't present) never applies.
            var resolvedBaseUrl = maxioSettings.ResolveBaseUrl();
            options.Server = new ServerOptions
            {
                Production = new ProductionOptions
                {
                    Us = new ProductionOptions.UsOptions { BaseUrl = resolvedBaseUrl, Site = string.Empty },
                    Eu = new ProductionOptions.EuOptions { BaseUrl = resolvedBaseUrl, Site = string.Empty }
                }
            };
        });

        services.AddSingleton<IPreviewTokenService, PreviewTokenService>();
        services.AddScoped<IBillingClient, MaxioBillingClient>();
        services.AddScoped<ISubscriptionService, SubscriptionService>();
    }
}
