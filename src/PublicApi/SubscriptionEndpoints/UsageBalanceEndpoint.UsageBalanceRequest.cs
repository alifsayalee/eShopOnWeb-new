namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

public class UsageBalanceRequest : BaseRequest
{
    public int SubscriptionId { get; set; }
    public string CallerReference { get; set; } = string.Empty;
    public bool CallerIsAdmin { get; set; }
}
