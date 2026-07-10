namespace Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

/// <summary>
/// The period-to-date balance for a metered component on a subscription.
/// </summary>
public record ComponentUsageBalance(int? UnitBalance);
