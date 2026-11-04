using System.Security.Cryptography;

namespace SPC.Tests.Infrastructure;

/// <summary>
/// RFC 6238 TOTP (HMAC-SHA1, 30 s, 6 digits) computed from the Base32 key that Identity hands out,
/// so tests behave like an authenticator app.
/// </summary>
public static class TotpTestHelper
{
    public static string ComputeCode(string base32Key, DateTimeOffset? at = null)
    {
        var key = DecodeBase32(base32Key);
        var timestep = (at ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / 30;

        var counter = BitConverter.GetBytes(timestep);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(counter);
        }

        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24)
                     | (hash[offset + 1] << 16)
                     | (hash[offset + 2] << 8)
                     | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    /// <summary>
    /// A six-digit code guaranteed to differ from the valid codes around now.
    /// </summary>
    public static string WrongCode(string base32Key)
    {
        var now = DateTimeOffset.UtcNow;
        var valid = Enumerable.Range(-3, 7)
            .Select(step => ComputeCode(base32Key, now.AddSeconds(step * 30)))
            .ToHashSet();
        var candidate = 0;
        while (valid.Contains(candidate.ToString("D6")))
        {
            candidate++;
        }
        return candidate.ToString("D6");
    }

    private static byte[] DecodeBase32(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var clean = input.Trim().TrimEnd('=').Replace(" ", string.Empty).ToUpperInvariant();
        var output = new List<byte>();
        int buffer = 0, bitsLeft = 0;
        foreach (var c in clean)
        {
            var value = alphabet.IndexOf(c);
            if (value < 0)
            {
                throw new FormatException($"Invalid Base32 character '{c}'.");
            }

            buffer = (buffer << 5) | value;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                output.Add((byte)(buffer >> (bitsLeft - 8)));
                bitsLeft -= 8;
            }
        }
        return output.ToArray();
    }
}
