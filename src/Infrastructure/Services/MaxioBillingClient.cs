using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using MaxioAdvancedBilling;
using MaxioAdvancedBilling.Core.ErrorResponse;
using MaxioAdvancedBilling.Core.Exceptions;
using MaxioAdvancedBilling.Errors;
using MaxioAdvancedBilling.Models;
using MaxioAdvancedBilling.Models.AnyOf;
using MaxioAdvancedBilling.Models.Enums;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;
using Microsoft.eShopWeb.Infrastructure.Configuration;

namespace Microsoft.eShopWeb.Infrastructure.Services;

/// <summary>
/// The single class in this repo that talks to Maxio Advanced Billing (plan.md §2.2). Implements the
/// provider-agnostic <see cref="IBillingClient"/> using the <c>AsadAli.AdvancedBilling.Sdk</c> NuGet
/// package's <see cref="MaxioAdvancedBillingClient"/>, mapping every SDK response to the ApplicationCore
/// DTOs and every SDK error to <see cref="BillingProviderException"/> (or <see cref="SubscriptionNotFoundException"/>
/// for a 404 on a known subscription id).
/// </summary>
public class MaxioBillingClient : IBillingClient
{
    private readonly MaxioAdvancedBillingClient _client;
    private readonly MaxioSettings _settings;

    public MaxioBillingClient(MaxioAdvancedBillingClient client, MaxioSettings settings)
    {
        _client = client;
        _settings = settings;
    }

    public async Task<IReadOnlyList<BillingPlan>> ListPlansAsync(CancellationToken ct = default)
    {
        try
        {
            var products = await _client.ProductFamilies.ListProductsForProductFamily(
                productFamilyId: $"handle:{_settings.ProductFamilyHandle}",
                dateField: null,
                filter: null,
                startDate: null,
                endDate: null,
                startDatetime: null,
                endDatetime: null,
                includeArchived: false,
                include: null,
                ct: ct);

            return products.Select(MapPlan).ToList();
        }
        catch (SdkException<ListProductsForProductFamilyError> ex)
        {
            if (ex.Error.TryGetString(out var message))
            {
                throw new BillingProviderException($"Could not list plans for family '{_settings.ProductFamilyHandle}': {message}", ex);
            }
            if (ex.Error.TryGetRawError(out var raw))
            {
                throw new BillingProviderException($"Could not list plans for family '{_settings.ProductFamilyHandle}': {DescribeRawError(raw)}", ex);
            }
            throw new BillingProviderException($"Could not list plans for family '{_settings.ProductFamilyHandle}'.", ex);
        }
    }

    public async Task<BillingCustomer> EnsureCustomerAsync(string reference, string email, string firstName, string lastName, CancellationToken ct = default)
    {
        var existing = await FindCustomerByReferenceAsync(reference, ct);
        if (existing is not null)
        {
            return existing;
        }

        try
        {
            var response = await _client.Customers.CreateCustomer(
                new CreateCustomerRequest
                {
                    Customer = new CreateCustomer
                    {
                        FirstName = firstName,
                        LastName = lastName,
                        Email = email,
                        Reference = reference
                    }
                },
                ct);

            return MapCustomer(response);
        }
        catch (SdkException<CreateCustomerError> ex)
        {
            if (ex.Error.TryGetCustomerErrorResponse1(out var errorResponse))
            {
                throw new BillingProviderException($"Could not create billing customer for '{reference}': {DescribeCustomerErrors(errorResponse)}", ex);
            }
            if (ex.Error.TryGetRawError(out var raw))
            {
                throw new BillingProviderException($"Could not create billing customer for '{reference}': {DescribeRawError(raw)}", ex);
            }
            throw new BillingProviderException($"Could not create billing customer for '{reference}'.", ex);
        }
    }

    public async Task<BillingCustomer?> FindCustomerByReferenceAsync(string reference, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.Customers.ReadCustomerByReference(reference, ct);
            return MapCustomer(response);
        }
        catch (SdkException<RawError> ex)
        {
            if (ex.Error.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }
            throw new BillingProviderException($"Could not look up billing customer '{reference}': {DescribeRawError(ex.Error)}", ex);
        }
    }

    public async Task<IReadOnlyList<BillingSubscription>> ListCustomerSubscriptionsAsync(int customerId, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.Customers.ListCustomerSubscriptions(customerId, ct);
            return response.Select(MapSubscription).ToList();
        }
        catch (SdkException<RawError> ex)
        {
            throw new BillingProviderException($"Could not list subscriptions for customer {customerId}: {DescribeRawError(ex.Error)}", ex);
        }
    }

    public async Task<BillingSubscription> CreateSubscriptionAsync(string customerReference, string productHandle, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.Subscriptions.CreateSubscription(
                new CreateSubscriptionRequest
                {
                    Subscription = new CreateSubscription
                    {
                        ProductHandle = productHandle,
                        CustomerReference = customerReference,
                        // Both seeded plans have "require a payment method" turned off (UC0), but the
                        // site still refuses to leave any balance uncollected under automatic card
                        // billing with no payment profile on file. Invoice collection defers billing
                        // to an invoice instead of an automatic card charge, which is what actually
                        // lets a card-free demo signup succeed -- confirmed against the live sandbox.
                        PaymentCollectionMethod = CollectionMethod.Invoice
                    }
                },
                ct);

            return MapSubscription(response);
        }
        catch (SdkException<CreateSubscriptionError> ex)
        {
            throw new BillingProviderException(
                $"Could not enroll '{customerReference}' in plan '{productHandle}': {DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError)}", ex);
        }
    }

    public async Task<BillingSubscription> GetSubscriptionAsync(int subscriptionId, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.Subscriptions.ReadSubscription(subscriptionId, include: null, ct);
            return MapSubscription(response);
        }
        catch (SdkException<RawError> ex)
        {
            if (ex.Error.StatusCode == HttpStatusCode.NotFound)
            {
                throw new SubscriptionNotFoundException(subscriptionId);
            }
            throw new BillingProviderException($"Could not read subscription {subscriptionId}: {DescribeRawError(ex.Error)}", ex);
        }
    }

    public async Task<bool> IsComponentMeteredAsync(string componentHandle, CancellationToken ct = default)
    {
        try
        {
            var component = await FindComponentAsync(componentHandle, ct);
            return component.Kind == ComponentKind.MeteredComponent;
        }
        catch (BillingProviderException)
        {
            return false;
        }
    }

    public async Task<UsageRecordResult> RecordUsageAsync(int subscriptionId, string componentHandle, double quantity, string? memo, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.SubscriptionComponents.CreateUsage(
                subscriptionId,
                $"handle:{componentHandle}",
                new CreateUsageRequest
                {
                    Usage = new CreateUsage
                    {
                        Quantity = quantity,
                        Memo = memo
                    }
                },
                ct);

            var usage = response.Usage ?? throw new BillingProviderException("Malformed usage response from Maxio.");
            return new UsageRecordResult(usage.Id ?? 0, ResolveQuantity(usage.Quantity, quantity), usage.Memo);
        }
        catch (SdkException<CreateUsageError> ex)
        {
            throw new BillingProviderException(
                $"Could not record usage on subscription {subscriptionId}: {DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError)}", ex);
        }
    }

    public async Task<ComponentUsageBalance> GetComponentBalanceAsync(int subscriptionId, string componentHandle, CancellationToken ct = default)
    {
        var componentId = await ResolveComponentIdAsync(componentHandle, ct);

        try
        {
            var response = await _client.SubscriptionComponents.ReadSubscriptionComponent(subscriptionId, componentId, ct);
            var component = response.Component ?? throw new BillingProviderException("Malformed subscription-component response from Maxio.");
            return new ComponentUsageBalance(component.UnitBalance);
        }
        catch (SdkException<ReadSubscriptionComponentError> ex)
        {
            if (ex.Error.TryGetNoContent(out var noContent))
            {
                throw new BillingProviderException($"Component '{componentHandle}' is not on subscription {subscriptionId}: {DescribeRawError(noContent)}", ex);
            }
            if (ex.Error.TryGetRawError(out var raw))
            {
                throw new BillingProviderException($"Could not read usage balance for subscription {subscriptionId}: {DescribeRawError(raw)}", ex);
            }
            throw new BillingProviderException($"Could not read usage balance for subscription {subscriptionId}.", ex);
        }
    }

    public async Task<PlanChangePreview> PreviewPlanChangeNowAsync(int subscriptionId, string targetProductHandle, CancellationToken ct = default)
    {
        var subscription = await GetSubscriptionAsync(subscriptionId, ct);

        try
        {
            var response = await _client.SubscriptionProducts.PreviewSubscriptionProductMigration(
                subscriptionId,
                new SubscriptionMigrationPreviewRequest
                {
                    Migration = new SubscriptionMigrationPreviewOptions
                    {
                        ProductHandle = targetProductHandle
                    }
                },
                ct);

            var migration = response.Migration ?? throw new BillingProviderException("Malformed migration-preview response from Maxio.");

            return new PlanChangePreview(
                subscriptionId,
                subscription.ProductHandle,
                targetProductHandle,
                PlanChangeTiming.Now,
                migration.ProratedAdjustmentInCents ?? 0,
                migration.ChargeInCents ?? 0,
                migration.CreditAppliedInCents ?? 0,
                migration.PaymentDueInCents ?? 0);
        }
        catch (SdkException<PreviewSubscriptionProductMigrationError> ex)
        {
            throw new BillingProviderException(
                $"Could not preview plan change for subscription {subscriptionId}: {DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError)}", ex);
        }
    }

    public async Task<BillingSubscription> CommitPlanChangeNowAsync(int subscriptionId, string targetProductHandle, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.SubscriptionProducts.MigrateSubscriptionProduct(
                subscriptionId,
                new SubscriptionProductMigrationRequest
                {
                    Migration = new SubscriptionProductMigration
                    {
                        ProductHandle = targetProductHandle
                    }
                },
                ct);

            return MapSubscription(response);
        }
        catch (SdkException<MigrateSubscriptionProductError> ex)
        {
            throw new BillingProviderException(
                $"Could not migrate subscription {subscriptionId} to '{targetProductHandle}': {DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError)}", ex);
        }
    }

    public async Task<BillingSubscription> SchedulePlanChangeAtRenewalAsync(int subscriptionId, string targetProductHandle, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.Subscriptions.UpdateSubscription(
                subscriptionId,
                new UpdateSubscriptionRequest
                {
                    Subscription = new UpdateSubscription
                    {
                        ProductHandle = targetProductHandle,
                        ProductChangeDelayed = true
                    }
                },
                ct);

            return MapSubscription(response);
        }
        catch (SdkException<UpdateSubscriptionError> ex)
        {
            throw new BillingProviderException(
                $"Could not schedule a plan change for subscription {subscriptionId} to '{targetProductHandle}': {DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError)}", ex);
        }
    }

    public async Task<BillingSubscription> PauseSubscriptionAsync(int subscriptionId, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.SubscriptionStatus.PauseSubscription(subscriptionId, body: null, ct);
            return MapSubscription(response);
        }
        catch (SdkException<PauseSubscriptionError> ex)
        {
            throw new BillingProviderException(
                $"Could not pause subscription {subscriptionId}: {DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError)}", ex);
        }
    }

    public async Task<BillingSubscription> ResumeSubscriptionAsync(int subscriptionId, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.SubscriptionStatus.ResumeSubscription(subscriptionId, calendarBillingResumptionCharge: null, ct);
            return MapSubscription(response);
        }
        catch (SdkException<ResumeSubscriptionError> ex)
        {
            throw new BillingProviderException(
                $"Could not resume subscription {subscriptionId}: {DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError)}", ex);
        }
    }

    public async Task<BillingSubscription> CancelSubscriptionAsync(int subscriptionId, bool endOfPeriod, string? reason, CancellationToken ct = default)
    {
        var body = new CancellationRequest
        {
            Subscription = new CancellationOptions
            {
                CancellationMessage = reason
            }
        };

        if (endOfPeriod)
        {
            try
            {
                await _client.SubscriptionStatus.InitiateDelayedCancellation(subscriptionId, body, ct);
            }
            catch (SdkException<InitiateDelayedCancellationError> ex)
            {
                if (ex.Error.TryGetNoContent(out var noContent))
                {
                    throw new BillingProviderException($"Could not schedule end-of-period cancellation for subscription {subscriptionId}: {DescribeRawError(noContent)}", ex);
                }
                throw new BillingProviderException(
                    $"Could not schedule end-of-period cancellation for subscription {subscriptionId}: {DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError)}", ex);
            }

            // InitiateDelayedCancellation returns only a confirmation message; re-read the subscription
            // so the caller sees the resulting cancel_at_end_of_period/state.
            return await GetSubscriptionAsync(subscriptionId, ct);
        }

        try
        {
            var response = await _client.SubscriptionStatus.CancelSubscription(subscriptionId, body, ct);
            return MapSubscription(response);
        }
        catch (SdkException<CancelSubscriptionApiError> ex)
        {
            if (ex.Error.TryGetNoContent(out var noContent))
            {
                throw new BillingProviderException($"Could not cancel subscription {subscriptionId}: {DescribeRawError(noContent)}", ex);
            }
            if (ex.Error.TryGetCancelSubscriptionErrorResponse(out var errorResponse))
            {
                throw new BillingProviderException($"Could not cancel subscription {subscriptionId}: {DescribeCancelError(errorResponse)}", ex);
            }
            if (ex.Error.TryGetRawError(out var raw))
            {
                throw new BillingProviderException($"Could not cancel subscription {subscriptionId}: {DescribeRawError(raw)}", ex);
            }
            throw new BillingProviderException($"Could not cancel subscription {subscriptionId}.", ex);
        }
    }

    public async Task<BillingSubscription> ReactivateSubscriptionAsync(int subscriptionId, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.SubscriptionStatus.ReactivateSubscription(subscriptionId, new ReactivateSubscriptionRequest(), ct);
            return MapSubscription(response);
        }
        catch (SdkException<ReactivateSubscriptionError> ex)
        {
            throw new BillingProviderException(
                $"Could not reactivate subscription {subscriptionId}: {DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError)}", ex);
        }
    }

    private async Task<int> ResolveComponentIdAsync(string componentHandle, CancellationToken ct)
    {
        var component = await FindComponentAsync(componentHandle, ct);
        return component.Id ?? throw new BillingProviderException($"Component '{componentHandle}' has no id.");
    }

    private async Task<Component> FindComponentAsync(string componentHandle, CancellationToken ct)
    {
        try
        {
            var response = await _client.Components.FindComponent(componentHandle, ct);
            return response.Component ?? throw new BillingProviderException($"Component '{componentHandle}' does not resolve.");
        }
        catch (SdkException<RawError> ex)
        {
            throw new BillingProviderException($"Component '{componentHandle}' does not resolve: {DescribeRawError(ex.Error)}", ex);
        }
    }

    private static BillingPlan MapPlan(ProductResponse response)
    {
        var product = response.Product ?? throw new BillingProviderException("Malformed product response from Maxio.");
        return new BillingPlan(
            product.Handle ?? string.Empty,
            product.Name ?? string.Empty,
            product.PriceInCents ?? 0,
            product.Interval ?? 1,
            product.IntervalUnit?.Value ?? "month",
            product.RequireCreditCard ?? false);
    }

    private static BillingCustomer MapCustomer(CustomerResponse response)
    {
        var customer = response.Customer;
        return new BillingCustomer(customer.Id ?? 0, customer.Reference ?? string.Empty, customer.Email ?? string.Empty);
    }

    private static BillingSubscription MapSubscription(SubscriptionResponse response)
    {
        var subscription = response.Subscription ?? throw new BillingProviderException("Malformed subscription response from Maxio.");
        return MapSubscription(subscription);
    }

    private static BillingSubscription MapSubscription(Subscription subscription) => new(
        subscription.Id ?? 0,
        subscription.State?.Value ?? "unknown",
        subscription.Product?.Handle ?? string.Empty,
        subscription.Product?.Name ?? string.Empty,
        subscription.Product?.PriceInCents ?? 0,
        subscription.Customer?.Id ?? 0,
        subscription.Customer?.Reference ?? string.Empty,
        subscription.CurrentPeriodEndsAt,
        subscription.CancelAtEndOfPeriod ?? false);

    private static double ResolveQuantity(Quantity1? quantity, double fallback)
    {
        if (quantity is null) return fallback;
        if (quantity.TryGetInt(out var intValue)) return intValue;
        if (quantity.TryGetString(out var stringValue) && double.TryParse(stringValue, out var parsed)) return parsed;
        return fallback;
    }

    private static string DescribeCustomerErrors(CustomerErrorResponse1 response)
    {
        var messages = new List<string>();
        if (response.Errors?.PerPage is { } perPage) messages.AddRange(perPage);
        if (response.Errors?.PricePoint is { } pricePoint) messages.AddRange(pricePoint);
        return messages.Count > 0 ? string.Join("; ", messages) : "validation failed.";
    }

    private static string DescribeCancelError(CancelSubscriptionErrorResponse response)
    {
        if (response.TryGetErrorListResponse1(out var list)) return string.Join("; ", list.Errors);
        if (response.TryGetSingleErrorResponse1(out var single)) return single.Error;
        return "the provider rejected the cancellation.";
    }

    private static string DescribeErrorListOrRaw(TryGetErrorListResponse1 tryGetList, TryGetRaw tryGetRaw)
    {
        if (tryGetList(out var list))
        {
            return string.Join("; ", list.Errors);
        }
        if (tryGetRaw(out var raw))
        {
            return DescribeRawError(raw);
        }
        return "the provider returned an error with no further detail.";
    }

    private static string DescribeRawError(RawError raw) => $"HTTP {(int)raw.StatusCode}: {raw.ReadAsString()}";

    private delegate bool TryGetErrorListResponse1(out ErrorListResponse1 value);
    private delegate bool TryGetRaw(out RawError value);
}
