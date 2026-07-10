using System.Text.Json.Serialization;

namespace Microsoft.eShopWeb.MaxioBillingTestApi.Models;

// One request DTO per endpoint, shaped to match the real Maxio API operation's own wire format --
// envelope wrapper + snake_case field names -- not merely whatever property names MaxioBillingClient's
// method happens to use internally. Binding only; no validation/coercion here.

public class EnsureCustomerRequest
{
    [JsonPropertyName("customer")]
    public CustomerFields Customer { get; set; } = new();

    public class CustomerFields
    {
        [JsonPropertyName("reference")]
        public string Reference { get; set; } = string.Empty;

        [JsonPropertyName("email")]
        public string Email { get; set; } = string.Empty;

        [JsonPropertyName("first_name")]
        public string FirstName { get; set; } = string.Empty;

        [JsonPropertyName("last_name")]
        public string LastName { get; set; } = string.Empty;
    }
}

public class CreateSubscriptionRequest
{
    [JsonPropertyName("subscription")]
    public SubscriptionFields Subscription { get; set; } = new();

    public class SubscriptionFields
    {
        [JsonPropertyName("product_handle")]
        public string ProductHandle { get; set; } = string.Empty;

        [JsonPropertyName("customer_reference")]
        public string CustomerReference { get; set; } = string.Empty;
    }
}

public class RecordUsageRequest
{
    [JsonPropertyName("usage")]
    public UsageFields Usage { get; set; } = new();

    public class UsageFields
    {
        [JsonPropertyName("quantity")]
        public double Quantity { get; set; }

        [JsonPropertyName("memo")]
        public string? Memo { get; set; }
    }
}

/// <summary>Used for both the migration preview and the immediate migration (commit) routes.</summary>
public class MigrationRequest
{
    [JsonPropertyName("migration")]
    public MigrationFields Migration { get; set; } = new();

    public class MigrationFields
    {
        [JsonPropertyName("product_handle")]
        public string ProductHandle { get; set; } = string.Empty;
    }
}

/// <summary>The delayed/at-renewal product-change route (PUT .../subscriptions/{id}.json).</summary>
public class UpdateSubscriptionRequest
{
    [JsonPropertyName("subscription")]
    public SubscriptionFields Subscription { get; set; } = new();

    public class SubscriptionFields
    {
        [JsonPropertyName("product_handle")]
        public string ProductHandle { get; set; } = string.Empty;
    }
}

/// <summary>The immediate-cancel route (DELETE .../subscriptions/{id}.json).</summary>
public class CancelSubscriptionRequest
{
    [JsonPropertyName("subscription")]
    public SubscriptionFields? Subscription { get; set; }

    public class SubscriptionFields
    {
        [JsonPropertyName("cancellation_message")]
        public string? CancellationMessage { get; set; }
    }
}
