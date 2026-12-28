using System.Text;
using System.Text.Json;

namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// Helpers to read sessions service responses.
/// </summary>
internal static class SessionsResponse
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    /// <summary>
    /// Creates the exception for a non-success response. The caller disposes the response.
    /// </summary>
    /// <param name="method">The request method.</param>
    /// <param name="path">The request path, without the query.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<SessionsException> CreateExceptionAsync(
        HttpMethod method,
        string path,
        HttpResponseMessage response,
        CancellationToken cancellationToken)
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

        return SessionsException.Create(method, path, response, body);
    }

    /// <summary>
    /// Deserializes the response body.
    /// </summary>
    /// <typeparam name="T">The body type.</typeparam>
    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(json) ?? throw new JsonException("The response body was empty.");
    }

    /// <summary>
    /// Reads one page of items and the link to the next page.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    public static async Task<(IReadOnlyList<T> Items, Uri? NextLink)> ReadPageAsync<T>(
        HttpResponseMessage response,
        string itemsProperty,
        CancellationToken cancellationToken)
    {
        var page = await ReadAsync<JsonElement>(response, cancellationToken).ConfigureAwait(false);

        var items = page.GetProperty(itemsProperty).Deserialize<IReadOnlyList<T>>() ?? [];

        var nextLink = page.TryGetProperty("nextLink", out var link) && link.ValueKind == JsonValueKind.String
            && link.GetString() is { Length: > 0 } value
                ? new Uri(value, UriKind.RelativeOrAbsolute)
                : null;

        return (items, nextLink);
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
}
