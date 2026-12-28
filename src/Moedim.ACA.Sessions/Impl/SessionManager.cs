using System.Runtime.CompilerServices;
using Moedim.ACA.Sessions.Models;

namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// Manages the sessions of a session pool.
/// </summary>
/// <param name="httpClient">The sessions HTTP client.</param>
public sealed class SessionManager(ISessionsHttpClient httpClient) : ISessionManager
{
    /// <inheritdoc/>
    public async Task<SessionInfo> GetSessionAsync(string sessionId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        using var response = await httpClient.SendAsync(
            new SessionsRequest { Method = HttpMethod.Get, Path = "session", SessionId = sessionId },
            cancellationToken).ConfigureAwait(false);

        return await SessionsResponse.ReadAsync<SessionInfo>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task DeleteSessionAsync(string sessionId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        using var response = await httpClient.SendAsync(
            new SessionsRequest { Method = HttpMethod.Delete, Path = "session", SessionId = sessionId },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<SessionInfo> ListSessionsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var pages = new PageGuard();
        Uri? nextLink = null;
        do
        {
            using var response = await httpClient.SendAsync(
                new SessionsRequest { Method = HttpMethod.Get, Path = "listSessions", AbsoluteUri = nextLink },
                cancellationToken).ConfigureAwait(false);

            (var sessions, nextLink) = await SessionsResponse
                .ReadPageAsync<SessionInfo>(response, "sessions", cancellationToken).ConfigureAwait(false);

            foreach (var session in sessions)
            {
                yield return session;
            }

            pages.Next(nextLink);
        }
        while (nextLink is not null);
    }
}
