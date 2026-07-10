using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.ApplicationCore.Interfaces;

/// <summary>
/// The subscription use-case surface (mirrors <see cref="IOrderService"/>). Every mutating method
/// enforces ownership: a caller may only act on their own subscription unless <c>callerIsAdmin</c>
/// is true, in which case any subscription id is allowed (UC2/UC4 "Customer own, or Admin any").
/// </summary>
public interface ISubscriptionService
{
    Task<IReadOnlyList<BillingPlan>> ListPlansAsync(CancellationToken ct = default);

    /// <summary>
    /// Enrolls <paramref name="buyerReference"/> in <paramref name="productHandle"/>. Idempotent: if the
    /// buyer already has a live subscription, that subscription is returned and no second enrollment is
    /// created (UC1).
    /// </summary>
    Task<BillingSubscription> SubscribeAsync(string buyerReference, string email, string productHandle, CancellationToken ct = default);

    Task<IReadOnlyList<BillingSubscription>> GetMySubscriptionsAsync(string buyerReference, CancellationToken ct = default);

    Task<UsageRecordResult> RecordUsageAsync(string callerReference, bool callerIsAdmin, int subscriptionId, double quantity, string? memo, CancellationToken ct = default);

    Task<ComponentUsageBalance> GetUsageBalanceAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationToken ct = default);

    /// <summary>Returns the preview together with an opaque token that must be echoed back to <see cref="CommitPlanChangeAsync"/>.</summary>
    Task<(PlanChangePreview Preview, string Token)> PreviewPlanChangeAsync(string callerReference, bool callerIsAdmin, int subscriptionId, string targetProductHandle, PlanChangeTiming timing, CancellationToken ct = default);

    /// <summary>Commits the plan change described by <paramref name="token"/> (from a prior preview). Rejects a stale, tampered, or expired token.</summary>
    Task<BillingSubscription> CommitPlanChangeAsync(string callerReference, bool callerIsAdmin, int subscriptionId, string token, CancellationToken ct = default);

    Task<BillingSubscription> PauseAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationToken ct = default);

    Task<BillingSubscription> ResumeAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationToken ct = default);

    Task<BillingSubscription> CancelAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationTiming timing, string? reason, CancellationToken ct = default);

    Task<BillingSubscription> ReactivateAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationToken ct = default);

    /// <summary>
    /// Best-effort hook for "one order placed → one billable unit" (UC2/§8): records a single
    /// <c>api-call</c> usage unit against the buyer's subscription, if they have one. Never throws —
    /// billing-provider failures here must never affect the checkout flow that called it.
    /// </summary>
    Task RecordOrderPlacedUsageAsync(string buyerReference, CancellationToken ct = default);
}
