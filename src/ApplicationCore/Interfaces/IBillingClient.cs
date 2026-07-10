using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.ApplicationCore.Interfaces;

/// <summary>
/// The single, provider-agnostic seam through which eShopOnWeb talks to a recurring-billing
/// provider. ApplicationCore depends only on this interface; the concrete provider (Maxio)
/// is implemented once, in Infrastructure.
/// </summary>
public interface IBillingClient
{
    Task<IReadOnlyList<BillingPlan>> ListPlansAsync(CancellationToken ct = default);

    /// <summary>
    /// Returns the existing customer for <paramref name="reference"/> if one exists, otherwise creates it.
    /// Idempotent on <paramref name="reference"/>.
    /// </summary>
    Task<BillingCustomer> EnsureCustomerAsync(string reference, string email, string firstName, string lastName, CancellationToken ct = default);

    Task<BillingCustomer?> FindCustomerByReferenceAsync(string reference, CancellationToken ct = default);

    Task<IReadOnlyList<BillingSubscription>> ListCustomerSubscriptionsAsync(int customerId, CancellationToken ct = default);

    Task<BillingSubscription> CreateSubscriptionAsync(string customerReference, string productHandle, CancellationToken ct = default);

    Task<BillingSubscription> GetSubscriptionAsync(int subscriptionId, CancellationToken ct = default);

    /// <summary>True only if <paramref name="componentHandle"/> resolves to a component of metered kind (UC2 precondition).</summary>
    Task<bool> IsComponentMeteredAsync(string componentHandle, CancellationToken ct = default);

    Task<UsageRecordResult> RecordUsageAsync(int subscriptionId, string componentHandle, double quantity, string? memo, CancellationToken ct = default);

    Task<ComponentUsageBalance> GetComponentBalanceAsync(int subscriptionId, string componentHandle, CancellationToken ct = default);

    Task<PlanChangePreview> PreviewPlanChangeNowAsync(int subscriptionId, string targetProductHandle, CancellationToken ct = default);

    Task<BillingSubscription> CommitPlanChangeNowAsync(int subscriptionId, string targetProductHandle, CancellationToken ct = default);

    Task<BillingSubscription> SchedulePlanChangeAtRenewalAsync(int subscriptionId, string targetProductHandle, CancellationToken ct = default);

    Task<BillingSubscription> PauseSubscriptionAsync(int subscriptionId, CancellationToken ct = default);

    Task<BillingSubscription> ResumeSubscriptionAsync(int subscriptionId, CancellationToken ct = default);

    Task<BillingSubscription> CancelSubscriptionAsync(int subscriptionId, bool endOfPeriod, string? reason, CancellationToken ct = default);

    Task<BillingSubscription> ReactivateSubscriptionAsync(int subscriptionId, CancellationToken ct = default);
}
