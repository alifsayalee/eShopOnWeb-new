using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;
using MinimalApi.Endpoint;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

/// <summary>
/// One management surface, four lifecycle actions (UC4): pause, resume, cancel (immediate or
/// end-of-period), reactivate. Customer may only act on their own subscription; Admin may target any.
/// </summary>
public class LifecycleEndpoint : IEndpoint<IResult, LifecycleRequest, ISubscriptionService>
{
    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscriptions/{subscriptionId}/lifecycle",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (int subscriptionId, LifecycleRequestBody body, ISubscriptionService subscriptionService, ClaimsPrincipal user) =>
            {
                var request = new LifecycleRequest
                {
                    SubscriptionId = subscriptionId,
                    Action = body.Action,
                    Timing = body.Timing,
                    Reason = body.Reason,
                    CallerReference = user.Identity!.Name!,
                    CallerIsAdmin = user.IsInRole(BlazorShared.Authorization.Constants.Roles.ADMINISTRATORS)
                };
                return await HandleAsync(request, subscriptionService);
            })
            .Produces<LifecycleResponse>()
            .WithTags("SubscriptionEndpoints");
    }

    public async Task<IResult> HandleAsync(LifecycleRequest request, ISubscriptionService subscriptionService)
    {
        var response = new LifecycleResponse(request.CorrelationId());

        try
        {
            response.Subscription = request.Action switch
            {
                LifecycleAction.Pause => await subscriptionService.PauseAsync(request.CallerReference, request.CallerIsAdmin, request.SubscriptionId),
                LifecycleAction.Resume => await subscriptionService.ResumeAsync(request.CallerReference, request.CallerIsAdmin, request.SubscriptionId),
                LifecycleAction.Cancel => await subscriptionService.CancelAsync(request.CallerReference, request.CallerIsAdmin, request.SubscriptionId, request.Timing, request.Reason),
                LifecycleAction.Reactivate => await subscriptionService.ReactivateAsync(request.CallerReference, request.CallerIsAdmin, request.SubscriptionId),
                _ => throw new ArgumentOutOfRangeException(nameof(request.Action), "Unknown lifecycle action.")
            };
            return Results.Ok(response);
        }
        catch (SubscriptionAccessDeniedException ex)
        {
            return Results.Json(ex.Message, statusCode: StatusCodes.Status403Forbidden);
        }
        catch (SubscriptionNotFoundException)
        {
            return Results.NotFound();
        }
        catch (Exception ex) when (ex is InvalidSubscriptionStateException or ArgumentOutOfRangeException)
        {
            return Results.UnprocessableEntity(ex.Message);
        }
        catch (BillingProviderException ex)
        {
            return BillingErrorResult.From(ex);
        }
    }
}
