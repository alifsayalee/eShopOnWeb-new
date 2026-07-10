namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

public class SubscribeRequest : BaseRequest
{
    public string CallerReference { get; set; } = string.Empty;
    public string ProductHandle { get; set; } = string.Empty;
}
