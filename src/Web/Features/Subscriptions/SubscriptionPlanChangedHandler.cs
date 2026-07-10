using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;

namespace Microsoft.eShopWeb.Web.Features.Subscriptions;

/// <summary>In-process reaction to a committed plan change (UC3 §2.5).</summary>
public class SubscriptionPlanChangedHandler : INotificationHandler<SubscriptionPlanChanged>
{
    private readonly IEmailSender _emailSender;
    private readonly IAppLogger<SubscriptionPlanChangedHandler> _logger;

    public SubscriptionPlanChangedHandler(IEmailSender emailSender, IAppLogger<SubscriptionPlanChangedHandler> logger)
    {
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task Handle(SubscriptionPlanChanged notification, CancellationToken cancellationToken)
    {
        await _emailSender.SendEmailAsync(
            notification.BuyerReference,
            "Your subscription plan changed",
            $"Subscription #{notification.SubscriptionId} moved from '{notification.FromProductHandle}' to '{notification.ToProductHandle}' ({notification.Timing}).");

        _logger.LogInformation(
            "Subscription {0} plan changed from '{1}' to '{2}' ({3}) for {4}.",
            notification.SubscriptionId,
            notification.FromProductHandle,
            notification.ToProductHandle,
            notification.Timing,
            notification.BuyerReference);
    }
}
