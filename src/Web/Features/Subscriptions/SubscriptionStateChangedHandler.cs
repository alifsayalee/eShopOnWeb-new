using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

namespace Microsoft.eShopWeb.Web.Features.Subscriptions;

/// <summary>In-process reaction to a lifecycle transition — pause/resume/cancel/reactivate (UC4 §2.5).</summary>
public class SubscriptionStateChangedHandler : INotificationHandler<SubscriptionStateChanged>
{
    private readonly IEmailSender _emailSender;
    private readonly IAppLogger<SubscriptionStateChangedHandler> _logger;

    public SubscriptionStateChangedHandler(IEmailSender emailSender, IAppLogger<SubscriptionStateChangedHandler> logger)
    {
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task Handle(SubscriptionStateChanged notification, CancellationToken cancellationToken)
    {
        await _emailSender.SendEmailAsync(
            notification.BuyerReference,
            "Your subscription status changed",
            $"Subscription #{notification.SubscriptionId} moved from '{notification.OldState}' to '{notification.NewState}'.");

        _logger.LogInformation(
            "Subscription {0} state changed from '{1}' to '{2}' for {3}.",
            notification.SubscriptionId,
            notification.OldState,
            notification.NewState,
            notification.BuyerReference);
    }
}
