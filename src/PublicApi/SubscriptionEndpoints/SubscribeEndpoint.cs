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

/// <summary>UC1 hero flow, programmatic surface. Mirrors <c>CreateCatalogItemEndpoint</c>'s shape.</summary>
public class SubscribeEndpoint : IEndpoint<IResult, SubscribeRequest, ISubscriptionService>
{
    public void AddRoute(IEndpointRouteBuilder app)
    {
        app.MapPost("api/subscriptions/subscribe",
            [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)] async
            (SubscribeRequestBody body, ISubscriptionService subscriptionService, ClaimsPrincipal user) =>
            {
                var userName = user.Identity!.Name!;
                var request = new SubscribeRequest { CallerReference = userName, ProductHandle = body.ProductHandle };
                return await HandleAsync(request, subscriptionService);
            })
            .Produces<SubscribeResponse>()
            .WithTags("SubscriptionEndpoints");
    }

    public async Task<IResult> HandleAsync(SubscribeRequest request, ISubscriptionService subscriptionService)
    {
        var response = new SubscribeResponse(request.CorrelationId());

        try
        {
            response.Subscription = await subscriptionService.SubscribeAsync(request.CallerReference, request.CallerReference, request.ProductHandle);
            return Results.Ok(response);
        }
        catch (BillingProviderException ex)
        {
            return Results.UnprocessableEntity(ex.Message);
        }
        catch (System.ArgumentException ex)
        {
            return Results.BadRequest(ex.Message);
        }
    }
}
