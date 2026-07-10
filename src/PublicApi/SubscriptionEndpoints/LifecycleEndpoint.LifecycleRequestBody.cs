using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

public class LifecycleRequestBody
{
    public LifecycleAction Action { get; set; }

    /// <summary>Only meaningful for <see cref="LifecycleAction.Cancel"/>.</summary>
    public CancellationTiming Timing { get; set; } = CancellationTiming.Immediate;

    public string? Reason { get; set; }
}
