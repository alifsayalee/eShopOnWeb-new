using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

public class PreviewPlanChangeRequest : BaseRequest
{
    public int SubscriptionId { get; set; }
    public string TargetProductHandle { get; set; } = string.Empty;
    public PlanChangeTiming Timing { get; set; } = PlanChangeTiming.Now;
    public string CallerReference { get; set; } = string.Empty;
    public bool CallerIsAdmin { get; set; }
}
