namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

public class CommitPlanChangeRequest : BaseRequest
{
    public int SubscriptionId { get; set; }
    public string Token { get; set; } = string.Empty;
    public string CallerReference { get; set; } = string.Empty;
    public bool CallerIsAdmin { get; set; }
}
