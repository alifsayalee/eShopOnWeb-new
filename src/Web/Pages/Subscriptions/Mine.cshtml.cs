using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ardalis.GuardClauses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;
using Microsoft.eShopWeb.Web.Features.Subscriptions;

namespace Microsoft.eShopWeb.Web.Pages.Subscriptions;

/// <summary>
/// UC2/UC3/UC4 management surface: view subscriptions, report usage and see the period balance,
/// preview/commit a plan change, and run the four lifecycle actions. Mirrors <c>OrderController.MyOrders</c>'s
/// shape for resolving the signed-in user, but as a Razor Page (there's no view-model service to route
/// through here — the ApplicationCore DTOs are simple enough to bind directly).
/// </summary>
[Authorize]
public class MineModel : PageModel
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly IAppLogger<MineModel> _logger;

    public MineModel(ISubscriptionService subscriptionService, IAppLogger<MineModel> logger)
    {
        _subscriptionService = subscriptionService;
        _logger = logger;
    }

    public IReadOnlyList<BillingSubscription> Subscriptions { get; set; } = Array.Empty<BillingSubscription>();
    public IReadOnlyList<BillingPlan> Plans { get; set; } = Array.Empty<BillingPlan>();
    public Dictionary<int, ComponentUsageBalance> Balances { get; } = new();
    public string? ErrorMessage { get; set; }
    public string? StatusMessage { get; set; }
    public PlanChangePreview? Preview { get; set; }
    public string? PreviewToken { get; set; }
    public int? PreviewSubscriptionId { get; set; }

    public async Task OnGet()
    {
        await LoadAsync();
    }

    public async Task<IActionResult> OnPostRecordUsage(int subscriptionId, double quantity, string? memo)
    {
        var userName = RequireUserName();
        try
        {
            var result = await _subscriptionService.RecordUsageAsync(userName, false, subscriptionId, quantity, memo);
            StatusMessage = $"Recorded {result.Quantity} unit(s) of usage on subscription #{subscriptionId}.";
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _logger.LogWarning("RecordUsage failed for subscription {0}: {1}", subscriptionId, ex.Message);
            ErrorMessage = DescribeFailure(ex);
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostPreviewPlanChange(int subscriptionId, string targetProductHandle, PlanChangeTiming timing)
    {
        var userName = RequireUserName();
        try
        {
            var (preview, token) = await _subscriptionService.PreviewPlanChangeAsync(userName, false, subscriptionId, targetProductHandle, timing);
            Preview = preview;
            PreviewToken = token;
            PreviewSubscriptionId = subscriptionId;
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _logger.LogWarning("PreviewPlanChange failed for subscription {0}: {1}", subscriptionId, ex.Message);
            ErrorMessage = DescribeFailure(ex);
        }

        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostCommitPlanChange(int subscriptionId, string token)
    {
        var userName = RequireUserName();
        try
        {
            await _subscriptionService.CommitPlanChangeAsync(userName, false, subscriptionId, token);
            StatusMessage = $"Plan change applied to subscription #{subscriptionId}.";
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _logger.LogWarning("CommitPlanChange failed for subscription {0}: {1}", subscriptionId, ex.Message);
            ErrorMessage = DescribeFailure(ex);
        }

        await LoadAsync();
        return Page();
    }

    public Task<IActionResult> OnPostPause(int subscriptionId) =>
        RunLifecycleActionAsync(subscriptionId, (svc, userName) => svc.PauseAsync(userName, false, subscriptionId));

    public Task<IActionResult> OnPostResume(int subscriptionId) =>
        RunLifecycleActionAsync(subscriptionId, (svc, userName) => svc.ResumeAsync(userName, false, subscriptionId));

    public Task<IActionResult> OnPostReactivate(int subscriptionId) =>
        RunLifecycleActionAsync(subscriptionId, (svc, userName) => svc.ReactivateAsync(userName, false, subscriptionId));

    public Task<IActionResult> OnPostCancel(int subscriptionId, CancellationTiming timing, string? reason) =>
        RunLifecycleActionAsync(subscriptionId, (svc, userName) => svc.CancelAsync(userName, false, subscriptionId, timing, reason));

    private async Task<IActionResult> RunLifecycleActionAsync(int subscriptionId, Func<ISubscriptionService, string, Task<BillingSubscription>> action)
    {
        var userName = RequireUserName();
        try
        {
            var result = await action(_subscriptionService, userName);
            StatusMessage = $"Subscription #{subscriptionId} is now '{result.State}'.";
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _logger.LogWarning("Lifecycle action failed for subscription {0}: {1}", subscriptionId, ex.Message);
            ErrorMessage = DescribeFailure(ex);
        }

        await LoadAsync();
        return Page();
    }

    private async Task LoadAsync()
    {
        var userName = RequireUserName();

        try
        {
            Subscriptions = await _subscriptionService.GetMySubscriptionsAsync(userName);
            Plans = await _subscriptionService.ListPlansAsync();

            foreach (var subscription in Subscriptions)
            {
                Balances[subscription.Id] = await _subscriptionService.GetUsageBalanceAsync(userName, false, subscription.Id);
            }
        }
        catch (BillingProviderException ex)
        {
            _logger.LogWarning("Could not load subscriptions for '{0}': {1}", userName, ex.Message);
            ErrorMessage ??= BillingErrorMessages.For(ex);
        }
    }

    private string RequireUserName()
    {
        Guard.Against.Null(User?.Identity?.Name, nameof(User.Identity.Name));
        return User.Identity.Name;
    }

    private static bool IsExpectedFailure(Exception ex) =>
        ex is BillingProviderException
            or InvalidSubscriptionStateException
            or SubscriptionAccessDeniedException
            or SubscriptionNotFoundException
            or ArgumentException
            or ArgumentOutOfRangeException;

    /// <summary>Uses the certified upstream-status-aware message for a billing-provider fault; every
    /// other expected exception type here already carries a clear, storefront-safe message.</summary>
    private static string DescribeFailure(Exception ex) =>
        ex is BillingProviderException billingEx ? BillingErrorMessages.For(billingEx) : ex.Message;
}
