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

/// <summary>
/// Preview a plan change (UC3 step 2). Returns the proration/cost preview plus an opaque token that
/// must be echoed back to <see cref="CommitPlanChangeEndpoint"/> — a stale preview is rejected there.
/// </summary>
public class PreviewPlanChangeEndpoint : IEndpoint<IResult, PreviewPlanChangeRequest, ISubscriptionService>
{
    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscriptions/{subscriptionId}/plan-change/preview",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (int subscriptionId, PreviewPlanChangeRequestBody body, ISubscriptionService subscriptionService, ClaimsPrincipal user) =>
            {
                var request = new PreviewPlanChangeRequest
                {
                    SubscriptionId = subscriptionId,
                    TargetProductHandle = body.TargetProductHandle,
                    Timing = body.Timing,
                    CallerReference = user.Identity!.Name!,
                    CallerIsAdmin = user.IsInRole(BlazorShared.Authorization.Constants.Roles.ADMINISTRATORS)
                };
                return await HandleAsync(request, subscriptionService);
            })
            .Produces<PreviewPlanChangeResponse>()
            .WithTags("SubscriptionEndpoints");
    }

    public async Task<IResult> HandleAsync(PreviewPlanChangeRequest request, ISubscriptionService subscriptionService)
    {
        var response = new PreviewPlanChangeResponse(request.CorrelationId());

        try
        {
            var (preview, token) = await subscriptionService.PreviewPlanChangeAsync(
                request.CallerReference, request.CallerIsAdmin, request.SubscriptionId, request.TargetProductHandle, request.Timing);
            response.Preview = preview;
            response.Token = token;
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
        catch (ArgumentException ex)
        {
            return Results.BadRequest(ex.Message);
        }
        catch (InvalidSubscriptionStateException ex)
        {
            return Results.UnprocessableEntity(ex.Message);
        }
        catch (BillingProviderException ex)
        {
            return BillingErrorResult.From(ex);
        }
    }
}
