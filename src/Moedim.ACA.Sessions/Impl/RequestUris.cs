namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// URI rules shared by the clients that attach a bearer token to their requests.
/// </summary>
internal static class RequestUris
{
    /// <summary>
    /// Determines whether two absolute URIs have the same scheme, host and port.
    /// </summary>
    public static bool IsSameOrigin(Uri target, Uri endpoint)
        => string.Equals(target.Scheme, endpoint.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(target.Host, endpoint.Host, StringComparison.OrdinalIgnoreCase)
            && target.Port == endpoint.Port;

    /// <summary>
    /// Gets the unescaped names of the parameters in a query string.
    /// </summary>
    public static HashSet<string> QueryNames(string query)
        => query
            .TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => Uri.UnescapeDataString(pair.Split('=')[0]))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Appends the parameters to the query. Null values and names already present are skipped.
    /// </summary>
    public static Uri AppendQuery(Uri target, IEnumerable<KeyValuePair<string, string?>> parameters)
    {
        var builder = new UriBuilder(target);
        var query = builder.Query.TrimStart('?');
        var present = QueryNames(query);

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
    /// Determines whether a value has a URI scheme, such as <c>https:</c>.
    /// </summary>
    public static bool HasScheme(string value)
    {
        var colon = value.IndexOf(':', StringComparison.Ordinal);
        var slash = value.IndexOf('/', StringComparison.Ordinal);
        return colon >= 0 && (slash < 0 || colon < slash);
    }
}
