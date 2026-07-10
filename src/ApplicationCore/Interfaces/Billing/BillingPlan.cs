namespace Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

/// <summary>
/// A recurring plan available for subscription, provider-agnostic.
/// </summary>
public record BillingPlan(
    string Handle,
    string Name,
    long PriceInCents,
    int Interval,
    string IntervalUnit,
    bool RequiresPaymentMethod);
