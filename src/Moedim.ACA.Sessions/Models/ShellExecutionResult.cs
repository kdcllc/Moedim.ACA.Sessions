using System.Globalization;
using System.Text.Json.Serialization;

namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Represents the result of a shell command.
/// </summary>
public sealed class ShellExecutionResult
{
    /// <summary>
    /// Gets or sets the unique identifier of the execution.
    /// </summary>
    [JsonPropertyName("id")]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the session identifier.
    /// </summary>
    [JsonPropertyName("identifier")]
    public string? Identifier { get; set; }

    /// <summary>
    /// Gets or sets the process exit code as reported by the service.
    /// </summary>
    [JsonPropertyName("status")]
    public required string Status { get; set; }

    /// <summary>
    /// Gets or sets the standard output.
    /// </summary>
    [JsonPropertyName("stdout")]
    public string? StdOut { get; set; }

    /// <summary>
    /// Gets or sets the standard error.
    /// </summary>
    [JsonPropertyName("stderr")]
    public string? StdErr { get; set; }

    /// <summary>
    /// Gets or sets the execution time in milliseconds.
    /// </summary>
    [JsonPropertyName("executionTimeInMilliseconds")]
    public long? ExecutionTimeInMilliseconds { get; set; }

    /// <summary>
    /// Gets or sets the error of the execution.
    /// </summary>
    [JsonPropertyName("error")]
    public SessionsError? Error { get; set; }

    /// <summary>
    /// Gets the exit code, or <see langword="null"/> when <see cref="Status"/> is not an integer.
    /// </summary>
    [JsonIgnore]
    public int? ExitCode => int.TryParse(Status, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code) ? code : null;

    /// <summary>
    /// Gets a value indicating whether the command exited with code 0.
    /// </summary>
    [JsonIgnore]
    public bool Succeeded => ExitCode == 0;

    /// <summary>
    /// Gets or sets the value of the <c>Operation-Location</c> response header.
    /// </summary>
    [JsonIgnore]
    public Uri? OperationLocation { get; set; }

    /// <summary>
    /// Gets or sets the value of the <c>operation-id</c> response header.
    /// </summary>
    [JsonIgnore]
    public string? OperationId { get; set; }
}
