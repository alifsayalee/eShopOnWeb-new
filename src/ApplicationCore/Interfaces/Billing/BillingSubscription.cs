using System;

namespace Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

/// <summary>
/// A subscription as reflected by the billing provider, provider-agnostic.
/// </summary>
public record BillingSubscription(
    int Id,
    string State,
    string ProductHandle,
    string ProductName,
    long ProductPriceInCents,
    int CustomerId,
    string CustomerReference,
    DateTimeOffset? CurrentPeriodEndsAt,
    bool CancelAtEndOfPeriod);
