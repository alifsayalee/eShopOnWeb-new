using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;
using MediatR;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

/// <summary>
/// Published after a subscription's plan change has been committed (UC3).
/// </summary>
public class SubscriptionPlanChanged : INotification
{
    public string BuyerReference { get; }
    public int SubscriptionId { get; }
    public string FromProductHandle { get; }
    public string ToProductHandle { get; }
    public PlanChangeTiming Timing { get; }

    public SubscriptionPlanChanged(string buyerReference, int subscriptionId, string fromProductHandle, string toProductHandle, PlanChangeTiming timing)
    {
        BuyerReference = buyerReference;
        SubscriptionId = subscriptionId;
        FromProductHandle = fromProductHandle;
        ToProductHandle = toProductHandle;
        Timing = timing;
    }
}
