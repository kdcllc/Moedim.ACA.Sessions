using System.Text.Json.Serialization;

namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Information about a session.
/// </summary>
public sealed class SessionInfo
{
    /// <summary>
    /// Gets or sets the session identifier.
    /// </summary>
    [JsonPropertyName("identifier")]
    public required string Identifier { get; set; }

    /// <summary>
    /// Gets or sets the entity tag.
    /// </summary>
    [JsonPropertyName("etag")]
    public string? ETag { get; set; }

    /// <summary>
    /// Gets or sets the creation time.
    /// </summary>
    [JsonPropertyName("createdAt")]
    public DateTimeOffset? CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets the last access time.
    /// </summary>
    [JsonPropertyName("lastAccessedAt")]
    public DateTimeOffset? LastAccessedAt { get; set; }

    /// <summary>
    /// Gets or sets the expiration time.
    /// </summary>
    [JsonPropertyName("expireAt")]
    public DateTimeOffset? ExpireAt { get; set; }

    // The service documents both "expireAt" and "expiresAt"; this only reads the second.
    [JsonInclude]
    [JsonPropertyName("expiresAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal DateTimeOffset? ExpiresAtAlias
    {
        get => null;
        set => ExpireAt ??= value;
    }
}
