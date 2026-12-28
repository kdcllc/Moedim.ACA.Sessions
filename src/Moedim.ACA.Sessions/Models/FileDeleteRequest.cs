namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Request model for deleting a file from a session.
/// </summary>
public sealed class FileDeleteRequest
{
    /// <summary>
    /// Gets or sets the session identifier.
    /// </summary>
    public required string SessionId { get; set; }

    /// <summary>
    /// Gets or sets the remote file name to delete.
    /// </summary>
    public required string RemoteFileName { get; set; }

    /// <summary>
    /// Gets or sets the optional directory of the file, relative to the session data directory.
    /// </summary>
    public string? Path { get; set; }
}
