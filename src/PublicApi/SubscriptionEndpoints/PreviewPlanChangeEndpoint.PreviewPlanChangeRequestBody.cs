using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

public class PreviewPlanChangeRequestBody
{
    public string TargetProductHandle { get; set; } = string.Empty;
    public PlanChangeTiming Timing { get; set; } = PlanChangeTiming.Now;
}
