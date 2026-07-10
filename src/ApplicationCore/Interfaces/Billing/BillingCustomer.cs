namespace Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

/// <summary>
/// A customer record in the billing provider, keyed by the stable eShopOnWeb user reference.
/// </summary>
public record BillingCustomer(int Id, string Reference, string Email);
