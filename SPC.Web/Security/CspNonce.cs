using System.Security.Cryptography;

namespace SPC.Web.Security;

/// <summary>
/// Per-request nonce for the Content-Security-Policy <c>script-src</c> (S7). The value lives in the request's
/// <see cref="HttpContext.Items"/>, so status-code and exception re-execution, which render the page in a new
/// service scope, still emit the nonce already sent in the response header.
/// </summary>
public sealed class CspNonce(IHttpContextAccessor httpContextAccessor)
{
    private static readonly object ItemKey = new();
    private string? _fallback;

    public string Value
    {
        get
        {
            var items = httpContextAccessor.HttpContext?.Items;
            if (items is null)
            {
                return _fallback ??= Create();
            }

            if (items[ItemKey] is not string nonce)
            {
                nonce = Create();
                items[ItemKey] = nonce;
            }

            return nonce;
        }
    }

    private static string Create() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
}
