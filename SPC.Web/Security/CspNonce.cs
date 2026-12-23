using System.Security.Cryptography;

namespace SPC.Web.Security;

/// <summary>
/// Per-request nonce for the Content-Security-Policy <c>script-src</c> (S7). Registered scoped, so the
/// response hardening middleware and the rendered document share the same value within one request.
/// </summary>
public sealed class CspNonce
{
    public string Value { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
}
