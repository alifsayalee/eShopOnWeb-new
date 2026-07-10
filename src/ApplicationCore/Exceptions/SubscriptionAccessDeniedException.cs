using System;

namespace Microsoft.eShopWeb.ApplicationCore.Exceptions;

/// <summary>
/// Thrown when a non-admin caller attempts to act on a subscription that does not belong to them.
/// </summary>
public class SubscriptionAccessDeniedException : Exception
{
    public SubscriptionAccessDeniedException()
        : base("You do not have access to this subscription.")
    {
    }

    public SubscriptionAccessDeniedException(string message) : base(message)
    {
    }

    public SubscriptionAccessDeniedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
