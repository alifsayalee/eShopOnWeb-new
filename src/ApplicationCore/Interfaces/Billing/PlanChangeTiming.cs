namespace Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

/// <summary>
/// When a plan change takes effect (UC3).
/// </summary>
public enum PlanChangeTiming
{
    /// <summary>Apply immediately, with a prorated charge or credit.</summary>
    Now,

    /// <summary>Apply at the next renewal, at the target plan's normal price (no proration).</summary>
    AtRenewal
}
