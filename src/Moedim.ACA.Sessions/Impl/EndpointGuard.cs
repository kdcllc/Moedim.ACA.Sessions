namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// Rejects endpoints that would send credentials over an unencrypted connection.
/// </summary>
internal static class EndpointGuard
{
    /// <summary>
    /// Throws when an absolute endpoint is neither https nor loopback http. Relative URIs pass through.
    /// </summary>
    /// <param name="endpoint">The endpoint to check.</param>
    /// <param name="paramName">The parameter name reported on failure.</param>
    internal static void ThrowIfInsecure(Uri endpoint, string paramName)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        if (!endpoint.IsAbsoluteUri)
        {
            return;
        }

        if (endpoint.Scheme == Uri.UriSchemeHttps
            || (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback))
        {
            return;
        }

        throw new ArgumentException(
            $"The endpoint scheme '{endpoint.Scheme}' is not allowed; https is required (http is allowed only for loopback addresses).",
            paramName);
    }
}
