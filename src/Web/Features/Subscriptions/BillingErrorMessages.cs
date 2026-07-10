using System.Net;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;

namespace Microsoft.eShopWeb.Web.Features.Subscriptions;

/// <summary>
/// Turns a <see cref="BillingProviderException"/>'s captured upstream status into a storefront-friendly
/// message, mirroring the same certified distinction PublicApi's <c>BillingErrorResult</c> applies to its
/// HTTP status: a genuine client/business-rule fault (404/422/409/400) is safe and useful to describe
/// directly; a transient/upstream server fault (5xx/429/unset) gets a generic "try again" message instead
/// of a raw technical description.
/// </summary>
internal static class BillingErrorMessages
{
    public static string For(BillingProviderException ex) => ex.UpstreamStatusCode switch
    {
        HttpStatusCode.NotFound => "That plan or subscription could not be found.",
        HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict or HttpStatusCode.BadRequest => ex.Message,
        _ => "The billing service is temporarily unavailable. Please try again in a moment."
    };
}
