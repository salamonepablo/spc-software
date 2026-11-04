using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace SPC.API.Services.Security;

/// <summary>
/// Random opaque tokens (refresh, remembered device, 2FA challenge). Only <see cref="Hash"/> is persisted.
/// </summary>
public static class OpaqueToken
{
    private const int SizeInBytes = 32;

    public static string Create() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(SizeInBytes));

    /// <summary>
    /// SHA-256 of the UTF-8 token, upper-case hex (64 characters).
    /// </summary>
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
