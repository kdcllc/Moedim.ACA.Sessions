using System.Text.Json.Serialization;

namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Represents the detailed result of a Python code execution.
/// </summary>
public sealed class CodeExecutionDetails
{
    /// <summary>
    /// Gets or sets the standard output (stdout) of the code execution.
    /// </summary>
    [JsonPropertyName("stdout")]
    public string? StdOut { get; set; }

    /// <summary>
    /// Gets or sets the standard error (stderr) of the code execution.
    /// </summary>
    [JsonPropertyName("stderr")]
    public string? StdErr { get; set; }

    /// <summary>
    /// Gets or sets the result of the code execution. A value that is not a JSON string is kept as raw JSON.
    /// </summary>
    [JsonPropertyName("executionResult")]
    [JsonConverter(typeof(RawJsonStringConverter))]
    public string? ExecutionResult { get; set; }

    /// <summary>
    /// Gets or sets the execution time in milliseconds.
    /// </summary>
    [JsonPropertyName("executionTimeInMilliseconds")]
    public long? ExecutionTimeInMilliseconds { get; set; }
}
