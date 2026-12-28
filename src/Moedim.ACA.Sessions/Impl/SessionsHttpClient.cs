using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moedim.ACA.Sessions.Options;

namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// Encapsulates HTTP client logic for communicating with a Sessions service.
/// Extracted from code interpreter logic so HTTP concerns are isolated.
/// </summary>
public sealed class SessionsHttpClient : ISessionsHttpClient
{
    private static readonly Action<ILogger, HttpMethod, string, Exception?> LogSending = LoggerMessage.Define<HttpMethod, string>(LogLevel.Debug, new EventId(1, nameof(SendAsync)), "Sending {Method} request to {Path}");

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    private readonly string[] _scopes;
    private readonly bool _validateIdentifiers;
    private readonly ILogger<SessionsHttpClient> _logger;
    private readonly HttpClient _httpClient;
    private readonly Uri _baseEndpoint;
    private readonly IAzureTokenProvider? _authTokenProvider;
    private readonly string _apiVersion;
    private readonly string _userAgent;

    /// <summary>
    ///     Initializes a new instance of the <see cref="SessionsHttpClient"/> class.
    /// </summary>
    /// <param name="httpClient"></param>
    /// <param name="options"></param>
    /// <param name="azureTokenProvider"></param>
    /// <param name="logger"></param>
    public SessionsHttpClient(
        HttpClient httpClient,
        IOptions<SessionsHttpClientOptions> options,
        IAzureTokenProvider azureTokenProvider,
        ILogger<SessionsHttpClient> logger)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options.Value);
        ArgumentNullException.ThrowIfNull(azureTokenProvider);
        ArgumentNullException.ThrowIfNull(logger);

        if (string.IsNullOrWhiteSpace(options.Value.ApiVersion))
        {
            throw new ArgumentException("ApiVersion cannot be null or empty.", nameof(options));
        }

        _apiVersion = options.Value.ApiVersion!;

        // Prefer a base endpoint from the settings, fall back to the options' endpoint.
        if (options.Value.Endpoint is null)
        {
            throw new ArgumentException("Endpoint must be provided in either settings or options.", nameof(options));
        }

        _httpClient = httpClient;
        _baseEndpoint = options.Value.Endpoint!;

        _scopes = options.Value.Scopes;
        _validateIdentifiers = options.Value.ValidateIdentifiers;
        _authTokenProvider = azureTokenProvider;
        _logger = logger;
        _userAgent = $"Moedim.ACA.Sessions/{typeof(SessionsHttpClient).Assembly.GetName().Version?.ToString() ?? "1.0.0"} (Language=dotnet)";
    }

    /// <inheritdoc/>
    public async Task<HttpResponseMessage> SendAsync(SessionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_validateIdentifiers && request.SessionId is not null)
        {
            SessionIdentifier.Validate(request.SessionId, nameof(request));
        }

        ValidateHeaders(request.Headers);

        var uri = BuildUri(request);

        using var message = new HttpRequestMessage(request.Method, uri)
        {
            Content = request.Content,
        };

        await AddHeadersAsync(message, request, cancellationToken).ConfigureAwait(false);

        // Only the path is logged or reported: the query carries the session identifier.
        var path = uri.AbsolutePath;
        LogSending(_logger, request.Method, path, null);

        HttpResponseMessage response;

        try
        {
            response = await _httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            throw new HttpRequestException(e.HttpRequestError, $"Error sending {request.Method} request to {path}.", e, e.StatusCode);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            string? body = null;
            try
            {
                var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                body = Decode(bytes, response.Content.Headers.ContentType?.CharSet);
            }
            catch (Exception e) when (e is HttpRequestException or IOException)
            {
                // The status code is still reported without the body.
            }

            throw SessionsException.Create(request.Method, path, response, body);
        }
    }

    // Error bodies are decoded leniently: an unknown charset or invalid bytes must never hide the status code.
    private static string Decode(byte[] bytes, string? charSet)
    {
        Encoding encoding = Utf8;
        if (!string.IsNullOrWhiteSpace(charSet))
        {
            try
            {
                encoding = Encoding.GetEncoding(charSet.Trim('"', ' '), EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
            }
            catch (ArgumentException)
            {
                encoding = Utf8;
            }
        }

        try
        {
            var preamble = encoding.Preamble;
            var offset = preamble.Length > 0 && bytes.AsSpan().StartsWith(preamble) ? preamble.Length : 0;
            return encoding.GetString(bytes, offset, bytes.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            return Utf8.GetString(bytes);
        }
    }

    private static void ValidateHeaders(IDictionary<string, string> headers)
    {
        foreach (var (name, value) in headers)
        {
            if (string.IsNullOrEmpty(name) || name.Any(char.IsControl) || (value is not null && value.Any(char.IsControl)))
            {
                throw new ArgumentException($"The header '{SafeName(name)}' contains control characters.", nameof(headers));
            }
        }

        static string SafeName(string? name) => new((name ?? string.Empty).Where(c => !char.IsControl(c)).ToArray());
    }

    // A path must stay relative to the pool endpoint: no scheme, no authority, no dot segments, no backslashes.
    private static void ValidatePath(string path)
    {
        var end = path.IndexOfAny(['?', '#']);
        var pathPart = end < 0 ? path : path[..end];

        if (pathPart.StartsWith('/') || pathPart.Contains('\\', StringComparison.Ordinal) || HasScheme(pathPart))
        {
            throw new ArgumentException("The path must be relative to the sessions endpoint.", nameof(path));
        }

        foreach (var segment in pathPart.Split('/'))
        {
            var unescaped = Uri.UnescapeDataString(segment);
            if (unescaped is "." or ".." || unescaped.Contains('\\', StringComparison.Ordinal))
            {
                throw new ArgumentException("The path cannot contain '.' or '..' segments.", nameof(path));
            }
        }

        static bool HasScheme(string value)
        {
            var colon = value.IndexOf(':', StringComparison.Ordinal);
            var slash = value.IndexOf('/', StringComparison.Ordinal);
            return colon >= 0 && (slash < 0 || colon < slash);
        }
    }

    private Uri BuildUri(SessionsRequest request)
    {
        Uri target;
        if (request.AbsoluteUri is { } link)
        {
            target = link.IsAbsoluteUri ? link : new Uri(_baseEndpoint, link);
        }
        else
        {
            ValidatePath(request.Path ?? string.Empty);
            target = new Uri(_baseEndpoint, request.Path);
        }

        // Never send the bearer token anywhere but the configured endpoint.
        if (!string.Equals(target.Scheme, _baseEndpoint.Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(target.Host, _baseEndpoint.Host, StringComparison.OrdinalIgnoreCase)
            || target.Port != _baseEndpoint.Port)
        {
            throw new InvalidOperationException("Refusing to send a request to a host other than the configured sessions endpoint.");
        }

        var builder = new UriBuilder(target);
        var query = builder.Query.TrimStart('?');

        // A link returned by the service may already carry some of these.
        var present = query
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => Uri.UnescapeDataString(pair.Split('=')[0]))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var parameters = new List<KeyValuePair<string, string?>>
        {
            new("identifier", request.SessionId),
            new("api-version", _apiVersion)
        };
        parameters.AddRange(request.Query);

        foreach (var (name, value) in parameters)
        {
            if (value is not null && present.Add(name))
            {
                var pair = $"{Uri.EscapeDataString(name)}={Uri.EscapeDataString(value)}";
                query = query.Length == 0 ? pair : $"{query}&{pair}";
            }
        }

        builder.Query = query;
        return builder.Uri;
    }

    /// <summary>
    /// Add required headers to the request instance.
    /// </summary>
    private async Task AddHeadersAsync(HttpRequestMessage message, SessionsRequest request, CancellationToken cancellationToken)
    {
        // User-Agent
        message.Headers.TryAddWithoutValidation("User-Agent", _userAgent);

        // Caller-supplied values go through header validation.
        foreach (var (name, value) in request.Headers)
        {
            message.Headers.Add(name, value);
        }

        // Optional auth header
        if (_authTokenProvider is not null)
        {
            var accessToken = await _authTokenProvider.GetTokenAsync(_scopes, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(accessToken.Token))
            {
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Token);
            }
        }
    }
}
