using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

namespace Microsoft.eShopWeb.Web.Features.Subscriptions;

/// <summary>
/// In-process reaction to a new subscription (UC1 §2.5): a stub confirmation "email" via the existing
/// <see cref="IEmailSender"/>, plus an audit log entry. Best-effort only — <see cref="ApplicationCore.Services.SubscriptionService"/>
/// already swallows and logs any handler failure, so a problem here never rolls back the subscription.
/// </summary>
public class SubscriptionActivatedHandler : INotificationHandler<SubscriptionActivated>
{
    private readonly IEmailSender _emailSender;
    private readonly IAppLogger<SubscriptionActivatedHandler> _logger;

    public SubscriptionActivatedHandler(IEmailSender emailSender, IAppLogger<SubscriptionActivatedHandler> logger)
    {
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task Handle(SubscriptionActivated notification, CancellationToken cancellationToken)
    {
        await _emailSender.SendEmailAsync(
            notification.BuyerReference,
            "Your subscription is active",
            $"You're subscribed to plan '{notification.ProductHandle}' (subscription #{notification.SubscriptionId}).");

        _logger.LogInformation(
            "Subscription {0} activated for {1} on plan '{2}'.",
            notification.SubscriptionId,
            notification.BuyerReference,
            notification.ProductHandle);
    }
}
