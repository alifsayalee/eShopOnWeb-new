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

/// <summary>UC1 hero flow: browse plans, subscribe. Mirrors <c>Pages/Basket/Index</c>'s shape.</summary>
[Authorize]
public class PlansModel : PageModel
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly IAppLogger<PlansModel> _logger;

    public PlansModel(ISubscriptionService subscriptionService, IAppLogger<PlansModel> logger)
    {
        _subscriptionService = subscriptionService;
        _logger = logger;
    }

    public IReadOnlyList<BillingPlan> Plans { get; set; } = Array.Empty<BillingPlan>();
    public string? ErrorMessage { get; set; }

    public async Task OnGet()
    {
        await LoadPlansAsync();
    }

    public async Task<IActionResult> OnPostSubscribe(string productHandle)
    {
        var userName = RequireUserName();

        try
        {
            await _subscriptionService.SubscribeAsync(userName, userName, productHandle);
            return RedirectToPage("Mine");
        }
        catch (BillingProviderException ex)
        {
            _logger.LogWarning("Subscribe failed for '{0}' to plan '{1}': {2}", userName, productHandle, ex.Message);
            ErrorMessage = BillingErrorMessages.For(ex);
            await LoadPlansAsync();
            return Page();
        }
        catch (ArgumentException ex)
        {
            _logger.LogWarning("Subscribe failed for '{0}' to plan '{1}': {2}", userName, productHandle, ex.Message);
            ErrorMessage = "We couldn't complete your subscription. Please try again in a moment.";
            await LoadPlansAsync();
            return Page();
        }
    }

    private async Task LoadPlansAsync()
    {
        try
        {
            Plans = await _subscriptionService.ListPlansAsync();
        }
        catch (BillingProviderException ex)
        {
            _logger.LogWarning("Could not list subscription plans: {0}", ex.Message);
            ErrorMessage = BillingErrorMessages.For(ex);
        }
    }

    private string RequireUserName()
    {
        Guard.Against.Null(User?.Identity?.Name, nameof(User.Identity.Name));
        return User.Identity.Name;
    }
}
