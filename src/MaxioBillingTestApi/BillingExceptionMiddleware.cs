using Microsoft.AspNetCore.Http;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;

namespace Microsoft.eShopWeb.MaxioBillingTestApi;

/// <summary>
/// Surfaces the typed exceptions <see cref="MaxioBillingClient"/> (via <c>IBillingClient</c>) throws as
/// REST-correct responses. This is routing/response-surfacing, not client logic -- the client's own typed
/// exceptions are the input; this middleware only decides the HTTP status they map to.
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
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            await context.Response.WriteAsJsonAsync(new { error = ex.Message });
        }
    }
}
