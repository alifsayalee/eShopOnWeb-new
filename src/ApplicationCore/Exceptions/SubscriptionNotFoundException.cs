using System;

namespace Microsoft.eShopWeb.ApplicationCore.Exceptions;

/// <summary>
/// Thrown when a requested subscription does not exist in the billing provider.
/// </summary>
public class SubscriptionNotFoundException : Exception
{
    public SubscriptionNotFoundException(int subscriptionId)
        : base($"No subscription found with id {subscriptionId}")
    {
    }

    public SubscriptionNotFoundException(string message) : base(message)
    {
    }

    public SubscriptionNotFoundException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
