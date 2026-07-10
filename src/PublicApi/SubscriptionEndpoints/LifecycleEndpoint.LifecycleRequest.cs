using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

public class LifecycleRequest : BaseRequest
{
    public int SubscriptionId { get; set; }
    public LifecycleAction Action { get; set; }
    public CancellationTiming Timing { get; set; } = CancellationTiming.Immediate;
    public string? Reason { get; set; }
    public string CallerReference { get; set; } = string.Empty;
    public bool CallerIsAdmin { get; set; }
}
