namespace Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

/// <summary>
/// When a cancellation takes effect (UC4).
/// </summary>
public enum CancellationTiming
{
    Immediate,
    EndOfPeriod
}
