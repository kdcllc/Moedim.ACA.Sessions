using System.Text.RegularExpressions;

namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Represents a request to execute a code snippet.
/// </summary>
public sealed partial class CodeExecutionRequest
{
    /// <summary>
    /// Gets or sets the unique session identifier.
    /// </summary>
    public required string SessionId { get; set; }

    /// <summary>
    /// Gets or sets the code snippet to be executed.
    /// The value read is sanitized when <see cref="SanitizeInput"/> is true.
    /// </summary>
    public required string Code
    {
        get => SanitizeCodeInput(field, SanitizeInput);
        set => field = value ?? string.Empty;
    }

    /// <summary>
    /// Sanitize input code by removing leading/trailing whitespace and backticks.
    /// </summary>
    public bool SanitizeInput { get; set; } = true;

    /// <summary>
    /// Code input type.
    /// </summary>
    public CodeInputType CodeInputType { get; set; } = CodeInputType.Inline;

    /// <summary>
    /// Code execution type.
    /// </summary>
    public CodeExecutionType CodeExecutionType { get; set; } = CodeExecutionType.Synchronous;

    /// <summary>
    /// Timeout in seconds for the code execution, from 1 to 220.
    /// </summary>
    public int TimeoutInSeconds { get; set; } = 100;

    /// <summary>
    /// Maximum length of the output streams.
    /// </summary>
    public int? OutputStreamsMaxLength { get; set; }

    /// <summary>
    /// Whether to return the result in Jupyter format.
    /// </summary>
    public bool? ReturnJupyterFormatExecutionResult { get; set; }

    /// <summary>
    /// Whether to run on an empty kernel.
    /// </summary>
    public bool? UseEmptyKernel { get; set; }

    /// <summary>
    /// Optional client operation id, sent as the <c>operation-id</c> header.
    /// </summary>
    public string? OperationId { get; set; }

    [GeneratedRegex(@"^(\s|`)*(?i:python)?\s*", RegexOptions.ExplicitCapture)]
    private static partial Regex RemoveLeadingWhitespaceBackticksPython();

    [GeneratedRegex(@"(\s|`)*$", RegexOptions.ExplicitCapture)]
    private static partial Regex RemoveTrailingWhitespaceBackticks();

    /// <summary>
    /// Sanitize input to the python REPL.
    /// Remove whitespace, backtick and "python" (if llm mistakes python console as terminal).
    /// </summary>
    /// <param name="code">The code to sanitize.</param>
    /// <param name="sanitize"></param>
    /// <returns>The sanitized code.</returns>
    private static string SanitizeCodeInput(string code, bool sanitize)
    {
        if (!sanitize)
        {
            return code;
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return string.Empty;
        }

        // Remove leading whitespace and backticks and python (if llm mistakes python console as terminal)
        code = RemoveLeadingWhitespaceBackticksPython().Replace(code, string.Empty);

        // Remove trailing whitespace and backticks
        code = RemoveTrailingWhitespaceBackticks().Replace(code, string.Empty);

        return code;
    }
}