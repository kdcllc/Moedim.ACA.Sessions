namespace Moedim.ACA.Sessions;

/// <summary>
/// Convenience methods for <see cref="ISessionsHttpClient"/>.
/// </summary>
public static class SessionsHttpClientExtensions
{
    /// <summary>
    /// Sends an HTTP request to the specified path and verifies the response is successful.
    /// </summary>
    /// <param name="client">The sessions HTTP client.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path relative to the pool management endpoint.</param>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="httpContent">The optional request content.</param>
    /// <returns>The successful response.</returns>
    public static Task<HttpResponseMessage> SendAsync(
        this ISessionsHttpClient client,
        HttpMethod method,
        string path,
        string sessionId,
        CancellationToken cancellationToken,
        HttpContent? httpContent = null)
    {
        ArgumentNullException.ThrowIfNull(client);

        return client.SendAsync(
            new SessionsRequest
            {
                Method = method,
                Path = path,
                SessionId = sessionId,
                Content = httpContent
            },
            cancellationToken);
    }
}
