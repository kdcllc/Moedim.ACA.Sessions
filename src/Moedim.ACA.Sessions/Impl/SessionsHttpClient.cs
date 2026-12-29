using System.Net.Http.Headers;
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

    private readonly string[] _scopes;
    private readonly bool _validateIdentifiers;
    private readonly ILogger<SessionsHttpClient> _logger;
    private readonly HttpClient _httpClient;
    private readonly Uri _baseEndpoint;
    private readonly IAzureTokenProvider? _authTokenProvider;
    private readonly string _apiVersion;
    private readonly TimeSpan _maxExecutionTimeout;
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
        _maxExecutionTimeout = options.Value.MaxExecutionTimeout;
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

        var executionTimeout = ReadExecutionTimeout(request);

        ValidateHeaders(request.Headers.Where(h => !string.Equals(h.Key, ExecutionTimeouts.HeaderName, StringComparison.OrdinalIgnoreCase)).ToDictionary(h => h.Key, h => h.Value));

        var uri = BuildUri(request);

        using var message = new HttpRequestMessage(request.Method, uri)
        {
            Content = request.Content,
        };

        await AddHeadersAsync(message, request, cancellationToken).ConfigureAwait(false);

        if (executionTimeout is { } timeout)
        {
            ExecutionTimeouts.Stamp(message, timeout, cancellationToken);
        }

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
            throw await SessionsResponse.CreateExceptionAsync(request.Method, path, response, cancellationToken).ConfigureAwait(false);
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
        // Uri trims white space, which would turn a checked ".. " into a dot segment.
        if (path.Length > 0 && (char.IsWhiteSpace(path[0]) || char.IsWhiteSpace(path[^1])))
        {
            throw new ArgumentException("The path cannot start or end with white space.", nameof(path));
        }

        var end = path.IndexOfAny(['?', '#']);
        var pathPart = end < 0 ? path : path[..end];

        if (pathPart.StartsWith('/') || pathPart.Contains('\\', StringComparison.Ordinal) || RequestUris.HasScheme(pathPart))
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
    }

    // The interpreters pass the execution timeout in an internal header; it is checked against the cap and never sent.
    private TimeSpan? ReadExecutionTimeout(SessionsRequest request)
    {
        if (!request.Headers.TryGetValue(ExecutionTimeouts.HeaderName, out var raw))
        {
            return null;
        }

        if (!int.TryParse(raw, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
        {
            throw new ArgumentException("The execution timeout is not a valid number of seconds.", nameof(request));
        }

        var timeout = TimeSpan.FromSeconds(seconds);
        if (timeout > _maxExecutionTimeout)
        {
            throw new ArgumentOutOfRangeException(nameof(request), seconds, $"The execution timeout cannot exceed {_maxExecutionTimeout.TotalSeconds:0} seconds (MaxExecutionTimeout).");
        }

        return timeout;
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
        if (!RequestUris.IsSameOrigin(target, _baseEndpoint))
        {
            throw new InvalidOperationException("Refusing to send a request to a host other than the configured sessions endpoint.");
        }

        var parameters = new List<KeyValuePair<string, string?>>
        {
            new("identifier", request.SessionId),
            new("api-version", _apiVersion)
        };
        parameters.AddRange(request.Query);

        // A link returned by the service may already carry some of these.
        return RequestUris.AppendQuery(target, parameters);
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
            if (string.Equals(name, ExecutionTimeouts.HeaderName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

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
