using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;

namespace Microsoft.eShopWeb.PublicApi.SubscriptionEndpoints;

/// <summary>
/// Maps a <see cref="BillingProviderException"/> to the HTTP status certified by the Maxio client
/// verification suite (a black-box behavioural contract run against <c>MaxioBillingClient</c> exposed as
/// its own microservice): 404/422/409/400 pass through as the real upstream fault they represent; a
/// transient or 5xx upstream fault (or no captured status at all) is abstracted as 502 Bad Gateway,
/// consistent across every subscription endpoint in this host.
/// </summary>
internal static class BillingErrorResult
{
    public static IResult From(BillingProviderException ex) => ex.UpstreamStatusCode switch
    {
        HttpStatusCode.NotFound => Results.NotFound(ex.Message),
        HttpStatusCode.UnprocessableEntity => Results.UnprocessableEntity(ex.Message),
        HttpStatusCode.Conflict => Results.Conflict(ex.Message),
        HttpStatusCode.BadRequest => Results.BadRequest(ex.Message),
        _ => Results.Json(ex.Message, statusCode: StatusCodes.Status502BadGateway)
    };
}
