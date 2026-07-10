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
using MinimalApi.Endpoint;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

/// <summary>Commit a previously previewed plan change (UC3 step 4). Rejects a stale/tampered/expired token.</summary>
public class CommitPlanChangeEndpoint : IEndpoint<IResult, CommitPlanChangeRequest, ISubscriptionService>
{
    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscriptions/{subscriptionId}/plan-change/commit",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (int subscriptionId, CommitPlanChangeRequestBody body, ISubscriptionService subscriptionService, ClaimsPrincipal user) =>
            {
                var request = new CommitPlanChangeRequest
                {
                    SubscriptionId = subscriptionId,
                    Token = body.Token,
                    CallerReference = user.Identity!.Name!,
                    CallerIsAdmin = user.IsInRole(BlazorShared.Authorization.Constants.Roles.ADMINISTRATORS)
                };
                return await HandleAsync(request, subscriptionService);
            })
            .Produces<CommitPlanChangeResponse>()
            .WithTags("SubscriptionEndpoints");
    }

    public async Task<IResult> HandleAsync(CommitPlanChangeRequest request, ISubscriptionService subscriptionService)
    {
        var response = new CommitPlanChangeResponse(request.CorrelationId());

        try
        {
            response.Subscription = await subscriptionService.CommitPlanChangeAsync(
                request.CallerReference, request.CallerIsAdmin, request.SubscriptionId, request.Token);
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
        catch (InvalidSubscriptionStateException ex)
        {
            // Covers a stale/tampered/expired preview token — the commit is rejected, never silently
            // applied at a different amount than what was previewed (UC3).
            return Results.UnprocessableEntity(ex.Message);
        }
        catch (BillingProviderException ex)
        {
            return BillingErrorResult.From(ex);
        }
    }
}
