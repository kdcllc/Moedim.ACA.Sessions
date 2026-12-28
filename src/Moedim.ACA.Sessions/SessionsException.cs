using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json;

namespace Moedim.ACA.Sessions;

/// <summary>
/// The exception thrown when the sessions service returns a non-success status code.
/// </summary>
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The standard constructors are declared; the status code constructor covers the rest.")]
public sealed class SessionsException : HttpRequestException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SessionsException"/> class.
    /// </summary>
    public SessionsException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionsException"/> class.
    /// </summary>
    /// <param name="message">The exception message.</param>
    public SessionsException(string? message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionsException"/> class.
    /// </summary>
    /// <param name="message">The exception message.</param>
    /// <param name="innerException">The inner exception.</param>
    public SessionsException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionsException"/> class.
    /// </summary>
    /// <param name="message">The exception message.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="errorCode">The service error code.</param>
    /// <param name="errorMessage">The service error message.</param>
    /// <param name="target">The service error target.</param>
    /// <param name="traceId">The service trace id.</param>
    /// <param name="responseBody">The raw response body.</param>
    /// <param name="requestId">The value of the <c>x-ms-request-id</c> header.</param>
    public SessionsException(
        string message,
        HttpStatusCode statusCode,
        string? errorCode = null,
        string? errorMessage = null,
        string? target = null,
        string? traceId = null,
        string? responseBody = null,
        string? requestId = null)
        : base(message, null, statusCode)
    {
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;
        Target = target;
        TraceId = traceId;
        ResponseBody = responseBody;
        RequestId = requestId;
    }

    /// <summary>
    /// Gets the error code from the <c>x-ms-error-code</c> header, otherwise from the response body.
    /// </summary>
    public string? ErrorCode { get; }

    /// <summary>
    /// Gets the service error message, or the raw body when the body cannot be parsed.
    /// </summary>
    public string? ErrorMessage { get; }

    /// <summary>
    /// Gets the service error target.
    /// </summary>
    public string? Target { get; }

    /// <summary>
    /// Gets the service trace id.
    /// </summary>
    public string? TraceId { get; }

    /// <summary>
    /// Gets the raw response body.
    /// </summary>
    public string? ResponseBody { get; }

    /// <summary>
    /// Gets the value of the <c>x-ms-request-id</c> response header.
    /// </summary>
    public string? RequestId { get; }

    internal static SessionsException Create(HttpMethod method, string path, HttpResponseMessage response, string? body)
    {
        var statusCode = response.StatusCode;
        var (code, message, target, traceId) = ParseBody(body);

        return new SessionsException(
            $"Request {method} {path} failed with status code {(int)statusCode} ({statusCode}).",
            statusCode,
            GetHeader(response, "x-ms-error-code") ?? code,
            message,
            target,
            traceId,
            body,
            GetHeader(response, "x-ms-request-id"));
    }

    private static string? GetHeader(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static (string? Code, string? Message, string? Target, string? TraceId) ParseBody(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return default;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, body, null, null);
            }

            var error = root.TryGetProperty("error", out var nested) && nested.ValueKind == JsonValueKind.Object ? nested : root;

            var code = GetString(error, "code");
            var message = GetString(error, "message") ?? GetString(error, "details");
            var target = GetString(error, "target");
            var traceId = GetString(error, "traceId") ?? GetString(root, "traceId");

            return code is null && message is null
                ? (null, body, target, traceId)
                : (code, message, target, traceId);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            // Parsing is best effort: a malformed body must never replace the status code error.
            return (null, body, null, null);
        }
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
