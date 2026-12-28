using Moedim.ACA.Sessions.Models;

namespace Moedim.ACA.Sessions;

/// <summary>
/// Manages the sessions of a session pool.
/// </summary>
public interface ISessionManager
{
    /// <summary>
    /// Gets information about a session.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The session information.</returns>
    Task<SessionInfo> GetSessionAsync(string sessionId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a session.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task DeleteSessionAsync(string sessionId, CancellationToken cancellationToken);

    /// <summary>
    /// Lists the sessions of the pool, following all pages.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sessions.</returns>
    IAsyncEnumerable<SessionInfo> ListSessionsAsync(CancellationToken cancellationToken = default);
}
