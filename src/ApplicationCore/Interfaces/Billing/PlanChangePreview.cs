namespace Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

/// <summary>
/// A preview of the cost impact of moving a subscription to a different plan.
/// </summary>
public record PlanChangePreview(
    int SubscriptionId,
    string FromProductHandle,
    string ToProductHandle,
    PlanChangeTiming Timing,
    long ProratedAdjustmentInCents,
    long ChargeInCents,
    long CreditAppliedInCents,
    long PaymentDueInCents);
