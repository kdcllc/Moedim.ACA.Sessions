using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Metadata for an entity: file or directory in the session.
/// </summary>
public sealed class RemoteFileMetadata
{
    /// <summary>
    /// The name of the entity.
    /// </summary>
    [Description("The name of the entity.")]
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    /// <summary>
    /// The size of the entity in bytes.
    /// </summary>
    [Description("The size of the entity in bytes.")]
    [JsonPropertyName("sizeInBytes")]
    public long? SizeInBytes { get; set; }

    /// <summary>
    /// The entity last modified time.
    /// </summary>
    [Description("The entity last modified time.")]
    [JsonPropertyName("lastModifiedAt")]
    public required DateTimeOffset LastModifiedAt { get; set; }

    /// <summary>
    /// The type of the entity content.
    /// </summary>
    [Description("The type of the entity content.")]
    [JsonPropertyName("contentType")]
    public string? ContentType { get; set; }

    /// <summary>
    /// Specifies the type of the entity. Can be either `file` or `directory`.
    /// </summary>
    [Description("The type of the entity.")]
    [JsonPropertyName("type")]
    public required string Type { get; set; }

    /// <summary>
    /// The directory containing the entity, relative to the session data directory.
    /// </summary>
    [Description("The directory containing the entity.")]
    [JsonPropertyName("directory")]
    public string? Directory { get; set; }

    /// <summary>
    /// Whether the entity is a directory.
    /// </summary>
    [Description("Whether the entity is a directory.")]
    public bool IsDirectory => string.Equals(Type, "Directory", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The full path of the entity.
    /// </summary>
    [Description("The full path of the entity.")]
    public string FullPath => Directory?.Trim('/') is { Length: > 0 } directory
        ? $"/mnt/data/{directory}/{Name}"
        : $"/mnt/data/{Name}";
}
