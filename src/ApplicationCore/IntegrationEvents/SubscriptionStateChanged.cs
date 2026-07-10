using MediatR;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

/// <summary>
/// Published after a lifecycle transition (pause/resume/cancel/reactivate) is committed (UC4).
/// </summary>
public class SubscriptionStateChanged : INotification
{
    public string BuyerReference { get; }
    public int SubscriptionId { get; }
    public string OldState { get; }
    public string NewState { get; }

    public SubscriptionStateChanged(string buyerReference, int subscriptionId, string oldState, string newState)
    {
        BuyerReference = buyerReference;
        SubscriptionId = subscriptionId;
        OldState = oldState;
        NewState = newState;
    }
}
