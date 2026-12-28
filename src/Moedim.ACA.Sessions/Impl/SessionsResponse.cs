using System.Text.Json;

namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// Helpers to read sessions service responses.
/// </summary>
internal static class SessionsResponse
{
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
}
