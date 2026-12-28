using System.Text.Json.Serialization;

namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Properties for code execution.
/// </summary>
internal sealed class CodeExecutionProperties
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CodeExecutionProperties"/> class.
    /// </summary>
    public CodeExecutionProperties(
        string pythonCode,
        int timeoutInSeconds,
        CodeInputType codeInputType,
        CodeExecutionType codeExecutionType)
    {
        PythonCode = pythonCode;
        TimeoutInSeconds = timeoutInSeconds;
        CodeInputType = codeInputType;
        CodeExecutionType = codeExecutionType;
    }

    /// <summary>
    /// Code input type.
    /// </summary>
    [JsonPropertyName("codeInputType")]
    public CodeInputType CodeInputType { get; }

    /// <summary>
    /// Code execution type.
    /// </summary>
    [JsonPropertyName("executionType")]
    public CodeExecutionType CodeExecutionType { get; }

    /// <summary>
    /// Timeout in seconds for the code execution.
    /// </summary>
    [JsonPropertyName("timeoutInSeconds")]
    public int TimeoutInSeconds { get; }

    /// <summary>
    /// The code to execute.
    /// </summary>
    [JsonPropertyName("code")]
    public string PythonCode { get; }

    /// <summary>
    /// Maximum length of the output streams.
    /// </summary>
    [JsonPropertyName("outputStreamsMaxLength")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? OutputStreamsMaxLength { get; init; }

    /// <summary>
    /// Whether to return the result in Jupyter format.
    /// </summary>
    [JsonPropertyName("returnJupyterFormatExecutionResult")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ReturnJupyterFormatExecutionResult { get; init; }

    /// <summary>
    /// Whether to run on an empty kernel.
    /// </summary>
    [JsonPropertyName("useEmptyKernel")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? UseEmptyKernel { get; init; }
}
