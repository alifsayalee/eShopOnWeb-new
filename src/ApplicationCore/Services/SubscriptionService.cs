using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.IntegrationEvents;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.ApplicationCore.Services;

/// <summary>
/// Orchestrates the subscription use cases (mirrors <see cref="OrderService"/>): validates input and
/// subscription state client-side, drives the single billing-provider seam (<see cref="IBillingClient"/>),
/// and publishes the corresponding in-process MediatR notification after a successful provider call
/// (best-effort; §2.5 — a handler failure never rolls back the provider-side change).
/// </summary>
public class SubscriptionService : ISubscriptionService
{
    // "End of life" states: a customer in one of these has no live enrollment, so a new Subscribe
    // call should create a fresh subscription rather than being treated as an idempotent no-op.
    private static readonly HashSet<string> DeadStates = new(StringComparer.OrdinalIgnoreCase)
    {
        "canceled", "expired", "failed_to_create"
    };

    // Per the Maxio SDK's own doc-comments (read from the cloned source, not memorized): the Hold/Pause
    // and Migrate-Product endpoints only accept subscriptions in these states; Reactivate only accepts
    // Canceled/TrialEnded; Resume only accepts OnHold ("on_hold" — NOT the transient "paused" state).
    private static readonly HashSet<string> PausableStates = new(StringComparer.OrdinalIgnoreCase) { "active", "trialing" };
    private static readonly HashSet<string> PlanChangeableStates = new(StringComparer.OrdinalIgnoreCase) { "active", "trialing" };
    private static readonly HashSet<string> ReactivatableStates = new(StringComparer.OrdinalIgnoreCase) { "canceled", "trial_ended" };
    private const string OnHoldState = "on_hold";

    private readonly IBillingClient _billingClient;
    private readonly IPreviewTokenService _previewTokenService;
    private readonly IPublisher _publisher;
    private readonly IAppLogger<SubscriptionService> _logger;
    private readonly SubscriptionCatalogOptions _catalogOptions;

    public SubscriptionService(
        IBillingClient billingClient,
        IPreviewTokenService previewTokenService,
        IPublisher publisher,
        IAppLogger<SubscriptionService> logger,
        SubscriptionCatalogOptions catalogOptions)
    {
        _billingClient = billingClient;
        _previewTokenService = previewTokenService;
        _publisher = publisher;
        _logger = logger;
        _catalogOptions = catalogOptions;
    }

    public Task<IReadOnlyList<BillingPlan>> ListPlansAsync(CancellationToken ct = default) =>
        _billingClient.ListPlansAsync(ct);

    public async Task<BillingSubscription> SubscribeAsync(string buyerReference, string email, string productHandle, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(buyerReference)) throw new ArgumentException("A buyer reference is required.", nameof(buyerReference));
        if (string.IsNullOrWhiteSpace(productHandle)) throw new ArgumentException("A product handle is required.", nameof(productHandle));

        var (firstName, lastName) = DeriveName(email, buyerReference);
        var customer = await _billingClient.EnsureCustomerAsync(buyerReference, email, firstName, lastName, ct);

        var existingSubscriptions = await _billingClient.ListCustomerSubscriptionsAsync(customer.Id, ct);
        var existing = existingSubscriptions.FirstOrDefault(s => !DeadStates.Contains(s.State));
        if (existing is not null)
        {
            // Duplicate subscribe (double-click, repeated call): never create a second enrollment (UC1).
            return existing;
        }

        var created = await _billingClient.CreateSubscriptionAsync(customer.Reference, productHandle, ct);

        await PublishBestEffort(new SubscriptionActivated(buyerReference, created.Id, created.ProductHandle));

        return created;
    }

    public async Task<IReadOnlyList<BillingSubscription>> GetMySubscriptionsAsync(string buyerReference, CancellationToken ct = default)
    {
        var customer = await _billingClient.FindCustomerByReferenceAsync(buyerReference, ct);
        if (customer is null)
        {
            return Array.Empty<BillingSubscription>();
        }

        return await _billingClient.ListCustomerSubscriptionsAsync(customer.Id, ct);
    }

    public async Task<UsageRecordResult> RecordUsageAsync(string callerReference, bool callerIsAdmin, int subscriptionId, double quantity, string? memo, CancellationToken ct = default)
    {
        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "Usage quantity must be a positive number.");
        }

        await GetOwnedSubscriptionAsync(subscriptionId, callerReference, callerIsAdmin, ct);
        await EnsureMeteredComponentAsync(ct);

        return await _billingClient.RecordUsageAsync(subscriptionId, _catalogOptions.MeteredComponentHandle, quantity, memo, ct);
    }

    public async Task<ComponentUsageBalance> GetUsageBalanceAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationToken ct = default)
    {
        await GetOwnedSubscriptionAsync(subscriptionId, callerReference, callerIsAdmin, ct);

        try
        {
            return await _billingClient.GetComponentBalanceAsync(subscriptionId, _catalogOptions.MeteredComponentHandle, ct);
        }
        catch (BillingProviderException ex)
        {
            // Read-back failing after a successful usage record must not fail the whole operation (UC2) —
            // callers of this method report the balance as unavailable rather than propagating.
            _logger.LogWarning("Could not read back the usage balance for subscription {0}: {1}", subscriptionId, ex.Message);
            return new ComponentUsageBalance(null);
        }
    }

    public async Task<(PlanChangePreview Preview, string Token)> PreviewPlanChangeAsync(string callerReference, bool callerIsAdmin, int subscriptionId, string targetProductHandle, PlanChangeTiming timing, CancellationToken ct = default)
    {
        var subscription = await GetOwnedSubscriptionAsync(subscriptionId, callerReference, callerIsAdmin, ct);

        if (string.Equals(subscription.ProductHandle, targetProductHandle, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The target plan is the same as the current plan.", nameof(targetProductHandle));
        }

        EnsurePlanChangeable(subscription);

        PlanChangePreview preview;
        if (timing == PlanChangeTiming.Now)
        {
            preview = await _billingClient.PreviewPlanChangeNowAsync(subscriptionId, targetProductHandle, ct);
        }
        else
        {
            var plans = await _billingClient.ListPlansAsync(ct);
            var targetPlan = plans.FirstOrDefault(p => string.Equals(p.Handle, targetProductHandle, StringComparison.OrdinalIgnoreCase));
            if (targetPlan is null)
            {
                throw new BillingProviderException($"Target plan '{targetProductHandle}' does not resolve — check the seed (UC0).");
            }

            // No proration at renewal: the preview is simply the target plan's normal price.
            preview = new PlanChangePreview(subscriptionId, subscription.ProductHandle, targetProductHandle, PlanChangeTiming.AtRenewal, 0, targetPlan.PriceInCents, 0, targetPlan.PriceInCents);
        }

        var token = _previewTokenService.Protect(preview);
        return (preview, token);
    }

    public async Task<BillingSubscription> CommitPlanChangeAsync(string callerReference, bool callerIsAdmin, int subscriptionId, string token, CancellationToken ct = default)
    {
        var subscription = await GetOwnedSubscriptionAsync(subscriptionId, callerReference, callerIsAdmin, ct);

        var preview = _previewTokenService.Unprotect(token);
        if (preview is null || preview.SubscriptionId != subscriptionId || !string.Equals(preview.FromProductHandle, subscription.ProductHandle, StringComparison.OrdinalIgnoreCase))
        {
            // Stale, tampered, expired, or the subscription moved since the preview was taken —
            // never silently apply a different amount than the one shown (UC3).
            throw new InvalidSubscriptionStateException("This plan-change preview is no longer valid — request a fresh preview before confirming.");
        }

        EnsurePlanChangeable(subscription);

        var result = preview.Timing == PlanChangeTiming.Now
            ? await _billingClient.CommitPlanChangeNowAsync(subscriptionId, preview.ToProductHandle, ct)
            : await _billingClient.SchedulePlanChangeAtRenewalAsync(subscriptionId, preview.ToProductHandle, ct);

        await PublishBestEffort(new SubscriptionPlanChanged(subscription.CustomerReference, subscriptionId, preview.FromProductHandle, preview.ToProductHandle, preview.Timing));

        return result;
    }

    public async Task<BillingSubscription> PauseAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationToken ct = default)
    {
        var subscription = await GetOwnedSubscriptionAsync(subscriptionId, callerReference, callerIsAdmin, ct);
        EnsureLegalTransition(subscription, PausableStates, "paused");

        var result = await _billingClient.PauseSubscriptionAsync(subscriptionId, ct);
        await PublishBestEffort(new SubscriptionStateChanged(subscription.CustomerReference, subscriptionId, subscription.State, result.State));
        return result;
    }

    public async Task<BillingSubscription> ResumeAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationToken ct = default)
    {
        var subscription = await GetOwnedSubscriptionAsync(subscriptionId, callerReference, callerIsAdmin, ct);
        if (!string.Equals(subscription.State, OnHoldState, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidSubscriptionStateException($"Subscription {subscriptionId} is '{subscription.State}'; only a paused (on_hold) subscription can be resumed.");
        }

        var result = await _billingClient.ResumeSubscriptionAsync(subscriptionId, ct);
        await PublishBestEffort(new SubscriptionStateChanged(subscription.CustomerReference, subscriptionId, subscription.State, result.State));
        return result;
    }

    public async Task<BillingSubscription> CancelAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationTiming timing, string? reason, CancellationToken ct = default)
    {
        var subscription = await GetOwnedSubscriptionAsync(subscriptionId, callerReference, callerIsAdmin, ct);
        if (DeadStates.Contains(subscription.State))
        {
            throw new InvalidSubscriptionStateException($"Subscription {subscriptionId} is already '{subscription.State}'.");
        }

        var result = await _billingClient.CancelSubscriptionAsync(subscriptionId, timing == CancellationTiming.EndOfPeriod, reason, ct);
        await PublishBestEffort(new SubscriptionStateChanged(subscription.CustomerReference, subscriptionId, subscription.State, result.State));
        return result;
    }

    public async Task<BillingSubscription> ReactivateAsync(string callerReference, bool callerIsAdmin, int subscriptionId, CancellationToken ct = default)
    {
        var subscription = await GetOwnedSubscriptionAsync(subscriptionId, callerReference, callerIsAdmin, ct);
        EnsureLegalTransition(subscription, ReactivatableStates, "reactivated");

        var result = await _billingClient.ReactivateSubscriptionAsync(subscriptionId, ct);
        await PublishBestEffort(new SubscriptionStateChanged(subscription.CustomerReference, subscriptionId, subscription.State, result.State));
        return result;
    }

    public async Task RecordOrderPlacedUsageAsync(string buyerReference, CancellationToken ct = default)
    {
        // Best-effort only: a Maxio hiccup here must never affect the order that just completed checkout.
        try
        {
            var customer = await _billingClient.FindCustomerByReferenceAsync(buyerReference, ct);
            if (customer is null)
            {
                return;
            }

            var subscriptions = await _billingClient.ListCustomerSubscriptionsAsync(customer.Id, ct);
            var subscription = subscriptions.FirstOrDefault(s => !DeadStates.Contains(s.State));
            if (subscription is null)
            {
                return;
            }

            if (!await IsMeteredComponentValidAsync(ct))
            {
                return;
            }

            await _billingClient.RecordUsageAsync(subscription.Id, _catalogOptions.MeteredComponentHandle, 1, "Order placed", ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Skipped recording order-placed usage for '{0}': {1}", buyerReference, ex.Message);
        }
    }

    private async Task<BillingSubscription> GetOwnedSubscriptionAsync(int subscriptionId, string callerReference, bool callerIsAdmin, CancellationToken ct)
    {
        var subscription = await _billingClient.GetSubscriptionAsync(subscriptionId, ct);
        if (!callerIsAdmin && !string.Equals(subscription.CustomerReference, callerReference, StringComparison.OrdinalIgnoreCase))
        {
            throw new SubscriptionAccessDeniedException($"Subscription {subscriptionId} does not belong to '{callerReference}'.");
        }

        return subscription;
    }

    private static void EnsureLegalTransition(BillingSubscription subscription, HashSet<string> legalFromStates, string actionDescription)
    {
        if (!legalFromStates.Contains(subscription.State))
        {
            throw new InvalidSubscriptionStateException(
                $"Subscription {subscription.Id} is '{subscription.State}' and cannot be {actionDescription}. Legal source states: {string.Join(", ", legalFromStates)}.");
        }
    }

    private static void EnsurePlanChangeable(BillingSubscription subscription)
    {
        if (!PlanChangeableStates.Contains(subscription.State))
        {
            throw new InvalidSubscriptionStateException(
                $"Subscription {subscription.Id} is '{subscription.State}' and cannot change plans. Reactivate it first if it is canceled.");
        }
    }

    private async Task EnsureMeteredComponentAsync(CancellationToken ct)
    {
        if (!await IsMeteredComponentValidAsync(ct))
        {
            throw new BillingProviderException(
                $"Component '{_catalogOptions.MeteredComponentHandle}' is not a metered component (or does not resolve) — fix the seed (UC0) before recording usage.");
        }
    }

    private async Task<bool> IsMeteredComponentValidAsync(CancellationToken ct) =>
        await _billingClient.IsComponentMeteredAsync(_catalogOptions.MeteredComponentHandle, ct);

    private async Task PublishBestEffort(INotification notification)
    {
        try
        {
            await _publisher.Publish(notification);
        }
        catch (Exception ex)
        {
            // The provider-side change already succeeded; a handler failure is logged only (§2.5).
            _logger.LogWarning("A subscription notification handler failed: {0}", ex.Message);
        }
    }

    private static (string FirstName, string LastName) DeriveName(string email, string fallback)
    {
        var localPart = email.Contains('@') ? email[..email.IndexOf('@')] : fallback;
        var segments = localPart.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length >= 2
            ? (segments[0], segments[1])
            : (localPart, "Customer");
    }
}
