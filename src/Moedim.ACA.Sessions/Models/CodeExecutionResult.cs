using System.Text.Json;
using System.Text.Json.Serialization;

namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Represents the result of a Python code execution.
/// </summary>
public sealed class CodeExecutionResult
{
    /// <summary>
    /// Gets or sets the unique identifier for the execution result.
    /// </summary>
    [JsonPropertyName("id")]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the session identifier.
    /// </summary>
    [JsonPropertyName("identifier")]
    public string? Identifier { get; set; }

    /// <summary>
    /// Gets or sets the execution type.
    /// </summary>
    [JsonPropertyName("executionType")]
    public string? ExecutionType { get; set; }

    /// <summary>
    /// Gets or sets the status of the execution (e.g., Succeeded, Failed).
    /// </summary>
    [JsonPropertyName("status")]
    public required string Status { get; set; }

    /// <summary>
    /// Gets or sets the detailed result of the execution.
    /// </summary>
    [JsonPropertyName("result")]
    public CodeExecutionDetails? Result { get; set; }

    /// <summary>
    /// Gets or sets the error of the execution.
    /// </summary>
    [JsonPropertyName("error")]
    public SessionsError? Error { get; set; }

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

    /// <summary>
    /// Returns a string representation of the execution result.
    /// </summary>
    public override string ToString()
    {
        return JsonSerializer.Serialize(new
        {
            id = Id,
            status = Status,
            result = Result?.ExecutionResult,
            stdOut = Result?.StdOut,
            stdErr = Result?.StdErr,
            executionTimeInMilliseconds = Result?.ExecutionTimeInMilliseconds
        });
    }
}