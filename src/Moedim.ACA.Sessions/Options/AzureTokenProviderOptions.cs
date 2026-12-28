namespace Moedim.ACA.Sessions.Options;

/// <summary>
/// Azure Microsoft Entra Provider.
/// </summary>
public class AzureTokenProviderOptions
{
    /// <summary>
    /// Number of minutes to refresh the token before it expires.
    /// </summary>
    public int RefreshBeforeMinutes { get; set; } = 5;

    /// <summary>
    /// Client id of the user-assigned managed identity used by the default credential.
    /// Ignored when a <see cref="Azure.Core.TokenCredential"/> is registered.
    /// </summary>
    public string? ManagedIdentityClientId { get; set; }
}
