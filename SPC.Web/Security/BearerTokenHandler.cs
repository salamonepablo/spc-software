using System.Net;
using System.Net.Http.Headers;

namespace SPC.Web.Security;

/// <summary>
/// Adds <c>Authorization: Bearer</c> for the current Web session to every API call. On a 401 it refreshes once and
/// retries; when the session cannot continue it is invalidated and <see cref="ISessionExpiredNotifier"/> is told.
/// Retrying a 401 is safe: the API rejects the request before its handler runs, so nothing changed.
/// </summary>
public sealed class BearerTokenHandler(
    ICurrentSessionAccessor sessionAccessor,
    ISessionTokenService tokens,
    ISessionExpiredNotifier expiredNotifier) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var sessionId = await sessionAccessor.GetSessionIdAsync();
        if (sessionId is null)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var accessToken = await tokens.GetAccessTokenAsync(sessionId, cancellationToken);
        if (accessToken is null)
        {
            await ExpireAsync(sessionId, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized) { RequestMessage = request };
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        var refreshed = await tokens.RefreshAfterUnauthorizedAsync(sessionId, accessToken, cancellationToken);
        if (refreshed is not null)
        {
            response.Dispose();
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            response = await base.SendAsync(request, cancellationToken);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                return response;
            }
        }

        await ExpireAsync(sessionId, cancellationToken);
        return response;
    }

    private async Task ExpireAsync(string sessionId, CancellationToken cancellationToken)
    {
        await tokens.InvalidateAsync(sessionId, cancellationToken);
        expiredNotifier.NotifySessionExpired();
    }
}
