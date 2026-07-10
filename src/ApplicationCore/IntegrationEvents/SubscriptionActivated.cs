using MediatR;

namespace Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

/// <summary>
/// Published after a subscription is successfully created for a user (UC1).
/// </summary>
public class SubscriptionActivated : INotification
{
    public string BuyerReference { get; }
    public int SubscriptionId { get; }
    public string ProductHandle { get; }

    public SubscriptionActivated(string buyerReference, int subscriptionId, string productHandle)
    {
        BuyerReference = buyerReference;
        SubscriptionId = subscriptionId;
        ProductHandle = productHandle;
    }
}
