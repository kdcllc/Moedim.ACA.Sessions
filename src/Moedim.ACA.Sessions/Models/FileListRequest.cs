namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Request model for listing the files of a session.
/// </summary>
public sealed class FileListRequest
{
    /// <summary>
    /// Gets or sets the session identifier.
    /// </summary>
    public required string SessionId { get; set; }

    /// <summary>
    /// Gets or sets the optional directory to list, relative to the session data directory.
    /// </summary>
    public string? Path { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether subdirectories are listed too.
    /// </summary>
    public bool Recursive { get; set; }
}
