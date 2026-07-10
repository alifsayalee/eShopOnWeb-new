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

/// <summary>Read the period-to-date metered usage balance (UC2 step 3).</summary>
public class UsageBalanceEndpoint : IEndpoint<IResult, UsageBalanceRequest, ISubscriptionService>
{
    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapGet("api/subscriptions/{subscriptionId}/usage",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (int subscriptionId, ISubscriptionService subscriptionService, ClaimsPrincipal user) =>
            {
                var request = new UsageBalanceRequest
                {
                    SubscriptionId = subscriptionId,
                    CallerReference = user.Identity!.Name!,
                    CallerIsAdmin = user.IsInRole(BlazorShared.Authorization.Constants.Roles.ADMINISTRATORS)
                };
                return await HandleAsync(request, subscriptionService);
            })
            .Produces<UsageBalanceResponse>()
            .WithTags("SubscriptionEndpoints");
    }

    public async Task<IResult> HandleAsync(UsageBalanceRequest request, ISubscriptionService subscriptionService)
    {
        var response = new UsageBalanceResponse(request.CorrelationId());

        try
        {
            response.Balance = await subscriptionService.GetUsageBalanceAsync(request.CallerReference, request.CallerIsAdmin, request.SubscriptionId);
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
    }
}
