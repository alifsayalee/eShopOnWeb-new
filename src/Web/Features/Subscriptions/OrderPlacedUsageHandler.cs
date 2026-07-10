using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;

namespace Microsoft.eShopWeb.Web.Features.Subscriptions;

/// <summary>
/// Bridges "an order was placed" into "record one api-call usage unit against the buyer's
/// subscription, if they have one" (UC2/§8). <see cref="ISubscriptionService.RecordOrderPlacedUsageAsync"/>
/// never throws, so a Maxio outage can never roll back or block checkout — the hard requirement this
/// hook exists under.
/// </summary>
public class OrderPlacedUsageHandler : INotificationHandler<OrderPlaced>
{
    private readonly ISubscriptionService _subscriptionService;

    public OrderPlacedUsageHandler(ISubscriptionService subscriptionService)
    {
        _subscriptionService = subscriptionService;
    }

    public Task Handle(OrderPlaced notification, CancellationToken cancellationToken) =>
        _subscriptionService.RecordOrderPlacedUsageAsync(notification.BuyerReference, cancellationToken);
}
