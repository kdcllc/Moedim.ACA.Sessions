namespace Moedim.ACA.Sessions;

/// <summary>
/// Describes one request to the sessions service.
/// </summary>
public sealed class SessionsRequest
{
    /// <summary>
    /// Gets or sets the HTTP method.
    /// </summary>
    public required HttpMethod Method { get; set; }

    /// <summary>
    /// Gets or sets the path relative to the pool management endpoint. Segments must already be URL-escaped.
    /// </summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the session identifier. When <see langword="null"/>, no <c>identifier</c> is sent.
    /// </summary>
    public string? SessionId { get; set; }

    /// <summary>
    /// Gets or sets the request content. It is disposed after the request is sent.
    /// </summary>
    public HttpContent? Content { get; set; }

    /// <summary>
    /// Gets the additional query parameters. Entries with null values are skipped.
    /// </summary>
    public IDictionary<string, string?> Query { get; } = new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the additional request headers.
    /// </summary>
    public IDictionary<string, string> Headers { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets a link returned by the service, such as <c>nextLink</c>. It replaces <see cref="Path"/>
    /// and must use the same scheme, host and port as the configured endpoint.
    /// </summary>
    public Uri? AbsoluteUri { get; set; }
}
