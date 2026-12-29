using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using Moedim.ACA.Sessions.Models;
using Moedim.ACA.Sessions.Options;

namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// The client for custom container session pools.
/// </summary>
public sealed class CustomContainerSessionClient : ICustomContainerSessionClient
{
    private const string Identifier = "identifier";

    private readonly HttpClient _httpClient;
    private readonly IAzureTokenProvider _tokenProvider;
    private readonly Uri _endpoint;
    private readonly string _apiVersion;
    private readonly string[] _scopes;
    private readonly bool _validateIdentifiers;
    private readonly string _userAgent;

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomContainerSessionClient"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="options">The options.</param>
    /// <param name="tokenProvider">The token provider.</param>
    public CustomContainerSessionClient(
        HttpClient httpClient,
        IOptions<CustomContainerSessionOptions> options,
        IAzureTokenProvider tokenProvider)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tokenProvider);

        if (options.Value.Endpoint is not { IsAbsoluteUri: true } endpoint)
        {
            throw new ArgumentException("An absolute Endpoint must be provided.", nameof(options));
        }

        EndpointGuard.ThrowIfInsecure(endpoint, nameof(options));

        if (string.IsNullOrWhiteSpace(options.Value.ManagementApiVersion))
        {
            throw new ArgumentException("ManagementApiVersion cannot be null or empty.", nameof(options));
        }

        _httpClient = httpClient;
        _tokenProvider = tokenProvider;
        _endpoint = endpoint;
        _apiVersion = options.Value.ManagementApiVersion;
        _scopes = options.Value.Scopes;
        _validateIdentifiers = options.Value.ValidateIdentifiers;
        _userAgent = $"Moedim.ACA.Sessions/{typeof(CustomContainerSessionClient).Assembly.GetName().Version?.ToString() ?? "1.0.0"} (Language=dotnet)";
    }

    /// <inheritdoc/>
    public Task<HttpResponseMessage> SendAsync(string sessionId, HttpRequestMessage request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateSessionId(sessionId);

        var target = Resolve(request.RequestUri);

        // A second identifier could select another session than the one the caller of this method named.
        if (RequestUris.QueryNames(target.Query).Contains(Identifier))
        {
            throw new InvalidOperationException("The request URI cannot carry its own identifier parameter.");
        }

        request.RequestUri = RequestUris.AppendQuery(target, [new(Identifier, sessionId)]);
        return SendAuthorizedAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
    }

    /// <inheritdoc/>
    public async Task<SessionInfo> GetSessionAsync(string sessionId, CancellationToken ct)
    {
        ValidateSessionId(sessionId);

        using var response = await ManageAsync(Management("getSession", sessionId), ct).ConfigureAwait(false);
        return await SessionsResponse.ReadAsync<SessionInfo>(response, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<SessionInfo> ListSessionsAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        var pages = new PageGuard();
        var uri = Management("listSessions", sessionId: null);
        Uri? nextLink;
        do
        {
            using var response = await ManageAsync(uri, ct).ConfigureAwait(false);

            (var sessions, nextLink) = await SessionsResponse
                .ReadPageAsync<SessionInfo>(response, "value", ct).ConfigureAwait(false);

            foreach (var session in sessions)
            {
                yield return session;
            }

            pages.Next(nextLink);

            if (nextLink is not null)
            {
                // The original string also covers root-relative links, which parse as file URIs on Unix.
                var link = new Uri(_endpoint, nextLink.OriginalString);
                EnsureSameOrigin(link);
                uri = RequestUris.AppendQuery(link, [new("api-version", _apiVersion)]);
            }
        }
        while (nextLink is not null);
    }

    /// <inheritdoc/>
    public async Task StopSessionAsync(string sessionId, CancellationToken ct)
    {
        ValidateSessionId(sessionId);

        using var response = await ManageAsync(Management("stopSession", sessionId), ct).ConfigureAwait(false);
    }

    private void ValidateSessionId(string sessionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        if (_validateIdentifiers)
        {
            SessionIdentifier.Validate(sessionId, nameof(sessionId));
        }
    }

    // The messages never echo the URI: its query may hold secrets.
    private Uri Resolve(Uri? requestUri)
    {
        const string NotRelative = "The request URI must be a relative path below the sessions endpoint.";

        if (requestUri is null || requestUri.IsAbsoluteUri)
        {
            throw new InvalidOperationException(NotRelative);
        }

        var value = requestUri.OriginalString;
        var end = value.IndexOfAny(['?', '#']);
        var path = end < 0 ? value : value[..end];

        // Uri trims white space and control characters, which would change what was checked here.
        // Separators are unescaped first, so "%2e%2e%2f" cannot hide a segment from this check.
        if (value.Any(char.IsControl)
            || (value.Length > 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1])))
            || path.StartsWith('/')
            || path.Contains('\\', StringComparison.Ordinal)
            || RequestUris.HasScheme(path)
            || Uri.UnescapeDataString(path).Split('/', '\\').Any(segment => segment is "." or ".."))
        {
            throw new InvalidOperationException(NotRelative);
        }

        var target = new Uri(_endpoint, requestUri);
        EnsureSameOrigin(target);
        return target;
    }

    private void EnsureSameOrigin(Uri target)
    {
        if (!RequestUris.IsSameOrigin(target, _endpoint))
        {
            throw new InvalidOperationException("Refusing to send a request to a host other than the configured sessions endpoint.");
        }
    }

    private Uri Management(string operation, string? sessionId)
        => RequestUris.AppendQuery(
            new Uri(_endpoint, ".management/" + operation),
            [new(Identifier, sessionId), new("api-version", _apiVersion)]);

    private async Task<HttpResponseMessage> ManageAsync(Uri uri, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        var response = await SendAuthorizedAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            throw await SessionsResponse.CreateExceptionAsync(request.Method, uri.AbsolutePath, response, ct).ConfigureAwait(false);
        }
    }

    private async Task<HttpResponseMessage> SendAuthorizedAsync(
        HttpRequestMessage request,
        HttpCompletionOption completion,
        CancellationToken ct)
    {
        var token = await _tokenProvider.GetTokenAsync(_scopes, ct).ConfigureAwait(false);
        request.Headers.Authorization = string.IsNullOrWhiteSpace(token.Token)
            ? null
            : new AuthenticationHeaderValue("Bearer", token.Token);

        // A caller-supplied Host would change the TLS server name and route the token elsewhere.
        request.Headers.Host = null;

        if (request.Headers.UserAgent.Count == 0)
        {
            request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
        }

        try
        {
            return await _httpClient.SendAsync(request, completion, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            throw new HttpRequestException(e.HttpRequestError, $"Error sending {request.Method} request to {request.RequestUri!.AbsolutePath}.", e, e.StatusCode);
        }
    }
}
