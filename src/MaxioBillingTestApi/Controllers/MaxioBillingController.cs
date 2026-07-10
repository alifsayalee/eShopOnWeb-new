using Microsoft.AspNetCore.Mvc;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.MaxioBillingTestApi.Models;

namespace Microsoft.eShopWeb.MaxioBillingTestApi.Controllers;

/// <summary>
/// Exposes every <see cref="IBillingClient"/> method (implemented by <c>MaxioBillingClient</c>) as an
/// HTTP route, one endpoint per method, per docs/maxio-billing-service-route-map.md. Each action only
/// binds its request, calls the client, and returns the client's own typed result untouched -- no
/// validation, reshaping, or per-test logic. Failures propagate as the client's typed exceptions and are
/// mapped to HTTP statuses by <see cref="BillingExceptionMiddleware"/>.
/// </summary>
[ApiController]
[Route("api/maxio")]
public class MaxioBillingController : ControllerBase
{
    private readonly IBillingClient _billingClient;

    public MaxioBillingController(IBillingClient billingClient)
    {
        _billingClient = billingClient;
    }

    // GET /product_families/{product_family_id}/products.json
    [HttpGet("product-families/{productFamilyId}/products")]
    public async Task<IActionResult> ListPlans(int productFamilyId, CancellationToken ct)
    {
        // productFamilyId is an ignored path param: ListPlansAsync targets the family configured on
        // MaxioSettings/SubscriptionCatalogOptions, not one supplied per call.
        var plans = await _billingClient.ListPlansAsync(ct);
        return Ok(plans);
    }

    // GET /customers/lookup.json -> POST /customers.json (idempotent ensure)
    [HttpPost("customers")]
    public async Task<IActionResult> EnsureCustomer([FromBody] EnsureCustomerRequest request, CancellationToken ct)
    {
        var customer = await _billingClient.EnsureCustomerAsync(request.Reference, request.Email, request.FirstName, request.LastName, ct);
        return Ok(customer);
    }

    // GET /customers/lookup.json
    [HttpGet("customers/lookup")]
    public async Task<IActionResult> FindCustomerByReference([FromQuery] string reference, CancellationToken ct)
    {
        var customer = await _billingClient.FindCustomerByReferenceAsync(reference, ct);
        return customer is null ? NotFound() : Ok(customer);
    }

    // GET /customers/{customer_id}/subscriptions.json
    [HttpGet("customers/{customerId}/subscriptions")]
    public async Task<IActionResult> ListCustomerSubscriptions(int customerId, CancellationToken ct)
    {
        var subscriptions = await _billingClient.ListCustomerSubscriptionsAsync(customerId, ct);
        return Ok(subscriptions);
    }

    // POST /subscriptions.json
    [HttpPost("subscriptions")]
    public async Task<IActionResult> CreateSubscription([FromBody] CreateSubscriptionRequest request, CancellationToken ct)
    {
        var subscription = await _billingClient.CreateSubscriptionAsync(request.CustomerReference, request.ProductHandle, ct);
        return Ok(subscription);
    }

    // GET /subscriptions/{subscription_id}.json
    [HttpGet("subscriptions/{subscriptionId}")]
    public async Task<IActionResult> GetSubscription(int subscriptionId, CancellationToken ct)
    {
        var subscription = await _billingClient.GetSubscriptionAsync(subscriptionId, ct);
        return Ok(subscription);
    }

    // GET /components/lookup.json?handle={handle}
    [HttpGet("metered-component/verify")]
    public async Task<IActionResult> VerifyMeteredComponent([FromQuery] string handle, CancellationToken ct)
    {
        var isMetered = await _billingClient.IsComponentMeteredAsync(handle, ct);
        return Ok(isMetered);
    }

    // POST /subscriptions/{subscription_id}/components/{component_id}/usages.json
    [HttpPost("subscriptions/{subscriptionId}/components/{componentId}/usages")]
    public async Task<IActionResult> RecordUsage(int subscriptionId, string componentId, [FromBody] RecordUsageRequest request, CancellationToken ct)
    {
        var result = await _billingClient.RecordUsageAsync(subscriptionId, componentId, request.Quantity, request.Memo, ct);
        return Ok(result);
    }

    // GET /subscriptions/{subscription_id}/components/{component_id}.json
    [HttpGet("subscriptions/{subscriptionId}/component-balance")]
    public async Task<IActionResult> GetComponentBalance(int subscriptionId, [FromQuery] string componentHandle, CancellationToken ct)
    {
        var balance = await _billingClient.GetComponentBalanceAsync(subscriptionId, componentHandle, ct);
        return Ok(balance);
    }

    // POST /subscriptions/{subscription_id}/migrations/preview.json
    [HttpPost("subscriptions/{subscriptionId}/migrations/preview")]
    public async Task<IActionResult> PreviewPlanChange(int subscriptionId, [FromBody] PlanChangeRequest request, CancellationToken ct)
    {
        var preview = await _billingClient.PreviewPlanChangeNowAsync(subscriptionId, request.ProductHandle, ct);
        return Ok(preview);
    }

    // POST /subscriptions/{subscription_id}/migrations.json (preserve_period=true)
    [HttpPost("subscriptions/{subscriptionId}/migrations")]
    public async Task<IActionResult> CommitPlanChange(int subscriptionId, [FromBody] PlanChangeRequest request, CancellationToken ct)
    {
        var subscription = await _billingClient.CommitPlanChangeNowAsync(subscriptionId, request.ProductHandle, ct);
        return Ok(subscription);
    }

    // PUT /subscriptions/{subscription_id}.json (product_change_delayed=true)
    [HttpPut("subscriptions/{subscriptionId}")]
    public async Task<IActionResult> SchedulePlanChangeAtRenewal(int subscriptionId, [FromBody] PlanChangeRequest request, CancellationToken ct)
    {
        var subscription = await _billingClient.SchedulePlanChangeAtRenewalAsync(subscriptionId, request.ProductHandle, ct);
        return Ok(subscription);
    }

    // POST /subscriptions/{subscription_id}/hold.json
    [HttpPost("subscriptions/{subscriptionId}/hold")]
    public async Task<IActionResult> PauseSubscription(int subscriptionId, CancellationToken ct)
    {
        var subscription = await _billingClient.PauseSubscriptionAsync(subscriptionId, ct);
        return Ok(subscription);
    }

    // POST /subscriptions/{subscription_id}/resume.json
    [HttpPost("subscriptions/{subscriptionId}/resume")]
    public async Task<IActionResult> ResumeSubscription(int subscriptionId, CancellationToken ct)
    {
        var subscription = await _billingClient.ResumeSubscriptionAsync(subscriptionId, ct);
        return Ok(subscription);
    }

    // DELETE /subscriptions/{subscription_id}.json (immediate) -- CancelSubscriptionAsync's own
    // `endOfPeriod` argument picks the deferred /delayed_cancel.json path internally when true, so
    // this single exposed route fronts both variants of the one client method (see route-map case (b)).
    [HttpDelete("subscriptions/{subscriptionId}")]
    public async Task<IActionResult> CancelSubscription(int subscriptionId, [FromBody] CancelSubscriptionRequest request, CancellationToken ct)
    {
        var subscription = await _billingClient.CancelSubscriptionAsync(subscriptionId, request.EndOfPeriod, request.Reason, ct);
        return Ok(subscription);
    }

    // PUT /subscriptions/{subscription_id}/reactivate.json
    [HttpPut("subscriptions/{subscriptionId}/reactivate")]
    public async Task<IActionResult> ReactivateSubscription(int subscriptionId, CancellationToken ct)
    {
        var subscription = await _billingClient.ReactivateSubscriptionAsync(subscriptionId, ct);
        return Ok(subscription);
    }
}
