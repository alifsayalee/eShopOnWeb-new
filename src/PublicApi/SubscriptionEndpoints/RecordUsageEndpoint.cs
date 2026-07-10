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
/// Report metered usage (UC2). Customer may only report against their own subscription; Admin may
/// target any subscription id — enforced by <see cref="ISubscriptionService"/>, not by route/role here.
/// </summary>
public class RecordUsageEndpoint : IEndpoint<IResult, RecordUsageRequest, ISubscriptionService>
{
    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscriptions/{subscriptionId}/usage",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (int subscriptionId, RecordUsageRequestBody body, ISubscriptionService subscriptionService, ClaimsPrincipal user) =>
            {
                var request = new RecordUsageRequest
                {
                    SubscriptionId = subscriptionId,
                    Quantity = body.Quantity,
                    Memo = body.Memo,
                    CallerReference = user.Identity!.Name!,
                    CallerIsAdmin = user.IsInRole(BlazorShared.Authorization.Constants.Roles.ADMINISTRATORS)
                };
                return await HandleAsync(request, subscriptionService);
            })
            .Produces<RecordUsageResponse>()
            .WithTags("SubscriptionEndpoints");
    }

    public async Task<IResult> HandleAsync(RecordUsageRequest request, ISubscriptionService subscriptionService)
    {
        var response = new RecordUsageResponse(request.CorrelationId());

        try
        {
            response.Result = await subscriptionService.RecordUsageAsync(
                request.CallerReference, request.CallerIsAdmin, request.SubscriptionId, request.Quantity, request.Memo);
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
        catch (System.ArgumentOutOfRangeException ex)
        {
            return Results.BadRequest(ex.Message);
        }
        catch (BillingProviderException ex)
        {
            return Results.UnprocessableEntity(ex.Message);
        }
    }
}
