using MediatR;

namespace Microsoft.eShopWeb.Web.Features.Subscriptions;

/// <summary>
/// Published from the checkout flow right after an order is created (plan.md §8: "one order placed →
/// one billable unit"). This lives in Web, not ApplicationCore, because it's a storefront-checkout
/// concern, not a subscription-domain concept — <see cref="OrderPlacedUsageHandler"/> is what bridges
/// it into <see cref="ApplicationCore.Interfaces.ISubscriptionService"/>.
/// </summary>
public class OrderPlaced : INotification
{
    public string BuyerReference { get; }

    public OrderPlaced(string buyerReference)
    {
        BuyerReference = buyerReference;
    }
}
