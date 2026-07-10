using System;
using System.Net;

namespace Microsoft.eShopWeb.ApplicationCore.Exceptions;

/// <summary>
/// Thrown when the billing provider rejects a request or a configured plan/component
/// does not match what an operation requires (e.g. a misconfigured seed, see UC0).
/// </summary>
public class BillingProviderException : Exception
{
    /// <summary>
    /// The real HTTP status Maxio responded with, when known. Lets a caller distinguish a
    /// client/input fault (e.g. 404/422/409) from a genuine upstream server fault, instead of
    /// collapsing every provider failure into one generic status.
    /// </summary>
    public HttpStatusCode? UpstreamStatusCode { get; }

    public BillingProviderException()
        : base("The billing provider rejected the request.")
    {
    }

    public BillingProviderException(string message) : base(message)
    {
    }

    public BillingProviderException(string message, Exception innerException) : base(message, innerException)
    {
    }

    public BillingProviderException(string message, HttpStatusCode? upstreamStatusCode, Exception innerException)
        : base(message, innerException)
    {
        UpstreamStatusCode = upstreamStatusCode;
    }

    /// <summary>For a client-side rejection with no underlying provider exception to wrap (e.g. a blank required field, rejected before any call is made).</summary>
    public BillingProviderException(string message, HttpStatusCode upstreamStatusCode) : base(message)
    {
        UpstreamStatusCode = upstreamStatusCode;
    }
}
