using Moedim.ACA.Sessions.Models;

namespace Moedim.ACA.Sessions;

/// <summary>
/// Talks to a custom container session pool: forwards requests to the container of a session and manages
/// sessions. The typed execution and file APIs are not supported by these pools.
/// </summary>
public interface ICustomContainerSessionClient
{
    /// <summary>
    /// Forwards a request to the container of a session. The session identifier is added to the query and the
    /// bearer token to the headers. A non-success status code does not throw; the caller owns the response,
    /// whose content is not buffered.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="request">The request. Its URI is relative to the pool endpoint, such as <c>api/run?x=1</c>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The response of the container. The caller disposes it.</returns>
    /// <exception cref="InvalidOperationException">
    /// The URI is not a relative path below the endpoint, or already has an <c>identifier</c> parameter.
    /// </exception>
    Task<HttpResponseMessage> SendAsync(string sessionId, HttpRequestMessage request, CancellationToken ct);

    /// <summary>
    /// Gets a session.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The session.</returns>
    /// <exception cref="SessionsException">The service returned a non-success status code.</exception>
    Task<SessionInfo> GetSessionAsync(string sessionId, CancellationToken ct);

    /// <summary>
    /// Lists the sessions of the pool.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The sessions.</returns>
    /// <exception cref="SessionsException">The service returned a non-success status code.</exception>
    IAsyncEnumerable<SessionInfo> ListSessionsAsync(CancellationToken ct = default);

    /// <summary>
    /// Stops a session.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the session is stopped.</returns>
    /// <exception cref="SessionsException">The service returned a non-success status code.</exception>
    Task StopSessionAsync(string sessionId, CancellationToken ct);
}
