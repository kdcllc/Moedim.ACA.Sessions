using System.Diagnostics.CodeAnalysis;

namespace Moedim.ACA.Sessions.Options;

/// <summary>
/// Options for custom container session pools, bound from <c>ACASessions:CustomContainer</c>.
/// </summary>
public sealed class CustomContainerSessionOptions
{
    /// <summary>
    /// Gets or sets the pool management endpoint. A trailing slash is added.
    /// </summary>
    public Uri? Endpoint
    {
        get;
        set => field = value is null ? null : WithTrailingSlash(value);
    }

    /// <summary>
    /// Gets or sets the API version of the session lifecycle calls.
    /// </summary>
    public string ManagementApiVersion { get; set; } = "2025-02-02-preview";

    /// <summary>
    /// Gets or sets the token scopes requested for the endpoint.
    /// </summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Bound from configuration and passed to the token provider.")]
    public string[] Scopes { get; set; } = ["https://dynamicsessions.io/.default"];

    /// <summary>
    /// Gets or sets a value indicating whether session identifiers are validated with <see cref="SessionIdentifier"/>.
    /// </summary>
    public bool ValidateIdentifiers { get; set; } = true;

    private static Uri WithTrailingSlash(Uri endpoint)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.AbsolutePath.EndsWith('/'))
        {
            return endpoint;
        }

        var builder = new UriBuilder(endpoint);
        builder.Path += "/";
        return builder.Uri;
    }
}
