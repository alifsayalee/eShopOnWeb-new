using System;

namespace Microsoft.eShopWeb.Infrastructure.Configuration;

/// <summary>
/// Typed configuration for the Maxio Advanced Billing provider (mirrors <c>CatalogSettings</c>'s
/// role — bound from configuration, never hardcoded). Bound from the "Maxio" section via
/// <c>services.Configure&lt;MaxioSettings&gt;(configuration.GetSection("Maxio"))</c>. The API key is
/// expected to come from .NET user-secrets / environment variables — never from a committed file
/// (§2.3/§5 of plan.md).
///
/// This is also the single place the outbound target server is resolved: <see cref="ResolveBaseUrl"/>
/// honors an explicit <see cref="BaseUrl"/> override verbatim; only when it is absent does it derive
/// the host from <see cref="Subdomain"/> + <see cref="Environment"/> (the Maxio data-center region,
/// a separate axis from the deployment target). This lets the identical build target production, a
/// dev/sandbox tenant, or a local mock server purely through configuration.
/// </summary>
public class MaxioSettings
{
    public string ApiKey { get; set; } = string.Empty;
    public string Subdomain { get; set; } = string.Empty;

    /// <summary>Maxio data-center region: "US" (default) or "EU". Not the deployment target — see <see cref="BaseUrl"/>.</summary>
    public string Environment { get; set; } = "US";

    /// <summary>
    /// Optional explicit override for the outbound base URL (e.g. a mock server for tests). When set,
    /// it wins verbatim over the Subdomain-derived host. Leave empty to derive from Subdomain+Environment.
    /// </summary>
    public string? BaseUrl { get; set; }

    public string ProductFamilyHandle { get; set; } = string.Empty;
    public int ProductFamilyId { get; set; }
    public string DefaultProductHandle { get; set; } = string.Empty;
    public int DefaultProductId { get; set; }
    public string AlternateProductHandle { get; set; } = string.Empty;
    public int AlternateProductId { get; set; }
    public string MeteredComponentHandle { get; set; } = string.Empty;
    public int MeteredComponentId { get; set; }

    public bool IsEuRegion => string.Equals(Environment, "EU", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resolution order this MUST honor (plan.md §2.3): explicit <see cref="BaseUrl"/> wins verbatim;
    /// otherwise derive from <see cref="Subdomain"/> + region.
    /// </summary>
    public string ResolveBaseUrl()
    {
        if (!string.IsNullOrWhiteSpace(BaseUrl))
        {
            return BaseUrl.TrimEnd('/');
        }

        return IsEuRegion
            ? $"https://{Subdomain}.ebilling.maxio.com"
            : $"https://{Subdomain}.chargify.com";
    }
}
