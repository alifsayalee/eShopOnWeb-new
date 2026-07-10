namespace Microsoft.eShopWeb;

/// <summary>
/// The non-secret, provider-agnostic identifiers this build's subscription feature targets
/// (mirrors <see cref="CatalogSettings"/>). Bound from the same "Maxio" configuration section
/// that <c>MaxioSettings</c> (Infrastructure) binds credentials/transport from — this class only
/// reads the handles it needs, so ApplicationCore never sees the API key or base URL.
/// </summary>
public class SubscriptionCatalogOptions
{
    public string ProductFamilyHandle { get; set; } = string.Empty;
    public string DefaultProductHandle { get; set; } = string.Empty;
    public string AlternateProductHandle { get; set; } = string.Empty;
    public string MeteredComponentHandle { get; set; } = string.Empty;
}
