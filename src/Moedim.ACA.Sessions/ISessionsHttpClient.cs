namespace Moedim.ACA.Sessions;

/// <summary>
/// Encapsulates HTTP client logic for communicating with a Sessions service.
/// Extracted from code interpreter logic so HTTP concerns are isolated.
/// </summary>
public interface ISessionsHttpClient
{
    /// <summary>
    /// Sends a request to the sessions service and verifies the response is successful.
    /// </summary>
    /// <param name="request">The request to send.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The successful response. The caller disposes it.</returns>
    /// <exception cref="SessionsException">The service returned a non-success status code.</exception>
    /// <exception cref="InvalidOperationException">The request points to a host other than the configured endpoint.</exception>
    Task<HttpResponseMessage> SendAsync(SessionsRequest request, CancellationToken cancellationToken);
}
