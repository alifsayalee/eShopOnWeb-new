namespace Microsoft.eShopWeb.MaxioBillingTestApi.Models;

// One request DTO per endpoint, shaped to the fields the corresponding Maxio API operation carries
// that MaxioBillingClient's method actually consumes. Binding only -- no validation/coercion here
// (that belongs in the client, if it belongs anywhere).

public class EnsureCustomerRequest
{
    public string Reference { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
}

public class CreateSubscriptionRequest
{
    public string CustomerReference { get; set; } = string.Empty;
    public string ProductHandle { get; set; } = string.Empty;
}

public class RecordUsageRequest
{
    public double Quantity { get; set; }
    public string? Memo { get; set; }
}

public class PlanChangeRequest
{
    public string ProductHandle { get; set; } = string.Empty;
}

public class CancelSubscriptionRequest
{
    public bool EndOfPeriod { get; set; }
    public string? Reason { get; set; }
}
