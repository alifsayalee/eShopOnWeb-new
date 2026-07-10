using System;

namespace Microsoft.eShopWeb.ApplicationCore.Exceptions;

/// <summary>
/// Thrown when a lifecycle or plan-change action is requested against a subscription
/// that is not currently in a state where that action is legal (UC3/UC4).
/// </summary>
public class InvalidSubscriptionStateException : Exception
{
    public InvalidSubscriptionStateException()
        : base("The subscription is not in a state that allows this action.")
    {
    }

    public InvalidSubscriptionStateException(string message) : base(message)
    {
    }

    public InvalidSubscriptionStateException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
