using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.ApplicationCore.Interfaces;

/// <summary>
/// Seals a <see cref="PlanChangePreview"/> into an opaque, tamper-evident, expiring token and back.
/// This is what lets UC3's "commit must match the previewed amount, or be rejected" rule hold without
/// any server-side persistence (the eShopOnWeb-side mapping stays stateless, per plan.md §8).
/// </summary>
public interface IPreviewTokenService
{
    string Protect(PlanChangePreview preview);

    /// <summary>Returns null if the token is missing, tampered with, expired, or malformed.</summary>
    PlanChangePreview? Unprotect(string token);
}
