using System;

namespace Microsoft.eShopWeb.ApplicationCore.Exceptions;

/// <summary>
/// Thrown when the billing provider rejects a request or a configured plan/component
/// does not match what an operation requires (e.g. a misconfigured seed, see UC0).
/// </summary>
public class BillingProviderException : Exception
{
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
}
