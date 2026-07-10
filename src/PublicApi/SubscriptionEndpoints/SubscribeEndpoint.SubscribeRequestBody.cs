namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

/// <summary>The wire-level POST body — the caller reference is taken from the JWT, not the client.</summary>
public class SubscribeRequestBody
{
    public string ProductHandle { get; set; } = string.Empty;
}
