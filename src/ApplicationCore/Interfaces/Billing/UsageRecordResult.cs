namespace Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

/// <summary>
/// The result of recording a unit of metered usage against a subscription.
/// </summary>
public record UsageRecordResult(long Id, double Quantity, string? Memo);
