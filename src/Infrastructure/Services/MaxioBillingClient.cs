using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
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
/// for a 404 on a known subscription id) -- carrying Maxio's real HTTP status code through wherever the
/// SDK exposes one, so callers can distinguish a client/input fault from a genuine upstream server fault
/// instead of collapsing every provider failure into one generic status.
/// </summary>
public class MaxioBillingClient : IBillingClient
{
    // ErrorListResponse1 / SingleErrorResponse1 / CustomerErrorResponse1 are the SDK's typed bodies for
    // validation/business-rule rejections -- per the SDK's own error-model design each of these is
    // associated with exactly one status (422), never surfaced as a literal field on the typed body itself.
    private const HttpStatusCode ValidationStatus = HttpStatusCode.UnprocessableEntity;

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
                throw new BillingProviderException($"Could not list plans for family '{_settings.ProductFamilyHandle}': {message}", null, ex);
            }
            if (ex.Error.TryGetRawError(out var raw))
            {
                throw new BillingProviderException($"Could not list plans for family '{_settings.ProductFamilyHandle}': {DescribeRawError(raw)}", raw.StatusCode, ex);
            }
            throw new BillingProviderException($"Could not list plans for family '{_settings.ProductFamilyHandle}'.", null, ex);
        }
    }

    public async Task<BillingCustomer> EnsureCustomerAsync(string reference, string email, string firstName, string lastName, CancellationToken ct = default)
    {
        // Reject before any call reaches the billing provider -- these are the two fields Maxio's own
        // customer-creation contract treats as mandatory (see the CreateCustomer model), so there is no
        // legitimate request to send without them.
        if (string.IsNullOrWhiteSpace(reference))
        {
            throw new BillingProviderException("Could not create billing customer: a customer reference is required.", HttpStatusCode.BadRequest);
        }
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new BillingProviderException("Could not create billing customer: a customer email is required.", HttpStatusCode.BadRequest);
        }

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
            var (message, status) = DescribeCreateCustomerError(ex.Error);
            throw new BillingProviderException($"Could not create billing customer for '{reference}': {message}", status, ex);
        }
        catch (JsonException)
        {
            // The SDK eagerly deserializes the 422 body into its narrow CustomerErrorResponse1/Errors
            // shape while constructing SdkException<CreateCustomerError> itself -- before any of our
            // own catch clauses or TryGet* calls run -- so a body shaped differently than that (common
            // for Maxio's real customer-validation errors) surfaces here as a bare JsonException instead
            // of the expected typed exception. Degrade to a clean validation rejection rather than
            // letting this escape as an unhandled 500.
            throw new BillingProviderException($"Could not create billing customer for '{reference}': the provider rejected the request with a validation error.", ValidationStatus);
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
            throw new BillingProviderException($"Could not look up billing customer '{reference}': {DescribeRawError(ex.Error)}", ex.Error.StatusCode, ex);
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
            throw new BillingProviderException($"Could not list subscriptions for customer {customerId}: {DescribeRawError(ex.Error)}", ex.Error.StatusCode, ex);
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
            var (message, status) = DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError);
            throw new BillingProviderException($"Could not enroll '{customerReference}' in plan '{productHandle}': {message}", status, ex);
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
            throw new BillingProviderException($"Could not read subscription {subscriptionId}: {DescribeRawError(ex.Error)}", ex.Error.StatusCode, ex);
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
            var (message, status) = DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError);
            throw new BillingProviderException($"Could not record usage on subscription {subscriptionId}: {message}", status, ex);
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
                throw new BillingProviderException($"Component '{componentHandle}' is not on subscription {subscriptionId}: {DescribeRawError(noContent)}", noContent.StatusCode, ex);
            }
            if (ex.Error.TryGetRawError(out var raw))
            {
                throw new BillingProviderException($"Could not read usage balance for subscription {subscriptionId}: {DescribeRawError(raw)}", raw.StatusCode, ex);
            }
            throw new BillingProviderException($"Could not read usage balance for subscription {subscriptionId}.", null, ex);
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
            var (message, status) = DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError);
            throw new BillingProviderException($"Could not preview plan change for subscription {subscriptionId}: {message}", status, ex);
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
            var (message, status) = DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError);
            throw new BillingProviderException($"Could not migrate subscription {subscriptionId} to '{targetProductHandle}': {message}", status, ex);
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
            var (message, status) = DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError);
            throw new BillingProviderException($"Could not schedule a plan change for subscription {subscriptionId} to '{targetProductHandle}': {message}", status, ex);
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
            var (message, status) = DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError);
            throw new BillingProviderException($"Could not pause subscription {subscriptionId}: {message}", status, ex);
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
            var (message, status) = DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError);
            throw new BillingProviderException($"Could not resume subscription {subscriptionId}: {message}", status, ex);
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
                    throw new BillingProviderException($"Could not schedule end-of-period cancellation for subscription {subscriptionId}: {DescribeRawError(noContent)}", noContent.StatusCode, ex);
                }
                var (message, status) = DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError);
                throw new BillingProviderException($"Could not schedule end-of-period cancellation for subscription {subscriptionId}: {message}", status, ex);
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
                throw new BillingProviderException($"Could not cancel subscription {subscriptionId}: {DescribeRawError(noContent)}", noContent.StatusCode, ex);
            }
            if (ex.Error.TryGetCancelSubscriptionErrorResponse(out var errorResponse))
            {
                throw new BillingProviderException($"Could not cancel subscription {subscriptionId}: {DescribeCancelError(errorResponse)}", ValidationStatus, ex);
            }
            if (ex.Error.TryGetRawError(out var raw))
            {
                throw new BillingProviderException($"Could not cancel subscription {subscriptionId}: {DescribeRawError(raw)}", raw.StatusCode, ex);
            }
            throw new BillingProviderException($"Could not cancel subscription {subscriptionId}.", null, ex);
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
            var (message, status) = DescribeErrorListOrRaw(ex.Error.TryGetErrorListResponse1, ex.Error.TryGetRawError);
            throw new BillingProviderException($"Could not reactivate subscription {subscriptionId}: {message}", status, ex);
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
            throw new BillingProviderException($"Component '{componentHandle}' does not resolve: {DescribeRawError(ex.Error)}", ex.Error.StatusCode, ex);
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

    /// <summary>
    /// Reads a <see cref="CreateCustomerError"/> whose typed body was already parsed successfully by the
    /// SDK (a shape the SDK's narrow <c>CustomerErrorResponse1</c>/<c>Errors</c> model couldn't parse
    /// throws a <see cref="JsonException"/> earlier, while the SDK itself constructs this exception --
    /// caught around the call site in <see cref="EnsureCustomerAsync"/>, since it happens before this
    /// method, or any <c>TryGet*</c> call, ever runs).
    /// </summary>
    private static (string Message, HttpStatusCode? Status) DescribeCreateCustomerError(CreateCustomerError error)
    {
        if (error.TryGetCustomerErrorResponse1(out var errorResponse))
        {
            return (DescribeCustomerErrors(errorResponse), ValidationStatus);
        }

        if (error.TryGetRawError(out var raw))
        {
            return (DescribeRawError(raw), raw.StatusCode);
        }

        return ("the provider rejected the request.", null);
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

    private static (string Message, HttpStatusCode? Status) DescribeErrorListOrRaw(TryGetErrorListResponse1 tryGetList, TryGetRaw tryGetRaw)
    {
        if (tryGetList(out var list))
        {
            return (string.Join("; ", list.Errors), ValidationStatus);
        }
        if (tryGetRaw(out var raw))
        {
            return (DescribeRawError(raw), raw.StatusCode);
        }
        return ("the provider returned an error with no further detail.", null);
    }

    private static string DescribeRawError(RawError raw) => $"HTTP {(int)raw.StatusCode}: {raw.ReadAsString()}";

    private delegate bool TryGetErrorListResponse1(out ErrorListResponse1 value);
    private delegate bool TryGetRaw(out RawError value);
}
