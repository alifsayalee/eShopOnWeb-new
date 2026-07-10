namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

public class RecordUsageRequestBody
{
    public double Quantity { get; set; }
    public string? Memo { get; set; }
}
