using System;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;

namespace Microsoft.eShopWeb.ApplicationCore.Services;

/// <summary>
/// HMAC-seals a <see cref="PlanChangePreview"/> so it can round-trip through the caller (a hidden
/// form field / an API request body) between preview and commit with no server-side storage.
/// The signing key is generated once per process: a restart invalidates every outstanding preview,
/// which is the correct fail-safe behavior here (force a fresh preview rather than risk honoring a
/// stale one). Registered as a singleton — see <c>ConfigureCoreServices</c>.
/// </summary>
public class PreviewTokenService : IPreviewTokenService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(5);
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    private record Payload(
        int SubscriptionId,
        string FromProductHandle,
        string ToProductHandle,
        PlanChangeTiming Timing,
        long ProratedAdjustmentInCents,
        long ChargeInCents,
        long CreditAppliedInCents,
        long PaymentDueInCents,
        DateTimeOffset ExpiresAtUtc);

    public string Protect(PlanChangePreview preview)
    {
        var payload = new Payload(
            preview.SubscriptionId,
            preview.FromProductHandle,
            preview.ToProductHandle,
            preview.Timing,
            preview.ProratedAdjustmentInCents,
            preview.ChargeInCents,
            preview.CreditAppliedInCents,
            preview.PaymentDueInCents,
            DateTimeOffset.UtcNow.Add(TokenLifetime));

        var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        var signature = ComputeSignature(payloadBytes);

        return $"{Base64UrlEncode(payloadBytes)}.{Base64UrlEncode(signature)}";
    }

    public PlanChangePreview? Unprotect(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 2)
        {
            return null;
        }

        byte[] payloadBytes;
        byte[] signature;
        try
        {
            payloadBytes = Base64UrlDecode(parts[0]);
            signature = Base64UrlDecode(parts[1]);
        }
        catch (FormatException)
        {
            return null;
        }

        var expectedSignature = ComputeSignature(payloadBytes);
        if (!CryptographicOperations.FixedTimeEquals(signature, expectedSignature))
        {
            return null;
        }

        Payload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Payload>(payloadBytes);
        }
        catch (JsonException)
        {
            return null;
        }

        if (payload is null || payload.ExpiresAtUtc < DateTimeOffset.UtcNow)
        {
            return null;
        }

        return new PlanChangePreview(
            payload.SubscriptionId,
            payload.FromProductHandle,
            payload.ToProductHandle,
            payload.Timing,
            payload.ProratedAdjustmentInCents,
            payload.ChargeInCents,
            payload.CreditAppliedInCents,
            payload.PaymentDueInCents);
    }

    private byte[] ComputeSignature(byte[] payloadBytes)
    {
        using var hmac = new HMACSHA256(_key);
        return hmac.ComputeHash(payloadBytes);
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }
}
