using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;

namespace Microsoft.eShopWeb.MaxioBillingTestApi;

/// <summary>
/// Surfaces the typed exceptions <see cref="MaxioBillingClient"/> (via <c>IBillingClient</c>) throws as
/// REST-correct responses. This is routing/response-surfacing, not client logic -- the client's own typed
/// exceptions (and the upstream status code they now carry) are the input; this middleware only decides
/// the HTTP status they map to.
///
/// A handful of upstream statuses are genuine client/input faults and are passed through as themselves;
/// anything else (429 rate-limit, 5xx, or no captured status at all) is a transient/upstream server
/// fault and is abstracted as 502 Bad Gateway -- this microservice acting as a gateway to Maxio.
/// </summary>
public class BillingExceptionMiddleware
{
    private readonly RequestDelegate _next;

    public BillingExceptionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (SubscriptionNotFoundException ex)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new { error = ex.Message });
        }
        catch (BillingProviderException ex)
        {
            context.Response.StatusCode = (int)ResolveStatusCode(ex.UpstreamStatusCode);
            await context.Response.WriteAsJsonAsync(new { error = ex.Message });
        }
    }

    private static HttpStatusCode ResolveStatusCode(HttpStatusCode? upstreamStatusCode) => upstreamStatusCode switch
    {
        HttpStatusCode.NotFound => HttpStatusCode.NotFound,
        HttpStatusCode.UnprocessableEntity => HttpStatusCode.UnprocessableEntity,
        HttpStatusCode.Conflict => HttpStatusCode.Conflict,
        HttpStatusCode.BadRequest => HttpStatusCode.BadRequest,
        _ => HttpStatusCode.BadGateway
    };
}
