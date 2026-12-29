using System.ComponentModel;
using System.Text.Json;
using Azure.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Moedim.ACA.Sessions.Models;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Moedim.ACA.Sessions.Agents;

/// <summary>
/// Plugin that enables code interpretation via ACA Sessions.
/// The host binds the session id, so the model can never choose which session it works in.
/// </summary>
public class CodeInterpreterPlugin
{
    private const int MaxMessageLength = 200;

    private const string ExecuteCodeDescription =
        """
        Executes Python code and returns the result of the execution.
        Start and end the code snippet with double quotes to define it as a string.
        Insert \n within the string wherever a new line should appear.
        Add spaces directly after \n sequences to replicate indentation.
        Use \" to include double quotes within the code without ending the string.
        Keep everything in a single line; the \n sequences will represent line breaks
        when the string is processed or displayed.
        """;

    private static readonly Action<ILogger, string, string, Exception?> LogCode =
        LoggerMessage.Define<string, string>(LogLevel.Trace, new EventId(1, nameof(ExecuteCodeAsync)), "Executing code in session {SessionId}: {Code}");

    private static readonly Action<ILogger, string, string, Exception?> LogResult =
        LoggerMessage.Define<string, string>(LogLevel.Debug, new EventId(2, nameof(ExecuteCodeAsync)), "Execution result in session {SessionId}: {Result}");

    private static readonly Action<ILogger, string, string, Exception?> LogToolError =
        LoggerMessage.Define<string, string>(LogLevel.Warning, new EventId(3, nameof(ToolError)), "Tool call in session {SessionId} failed with {ExceptionType}");

    private readonly ICodeInterpreter _codeInterpreter;
    private readonly ILogger<CodeInterpreterPlugin> _logger;
    private readonly string _sessionId;

    /// <summary>
    /// Initializes a new instance of the <see cref="CodeInterpreterPlugin"/> class.
    /// </summary>
    /// <param name="codeInterpreter">The code interpreter.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="sessionId">The session every tool call of this plugin runs in.</param>
    /// <exception cref="ArgumentException">The session identifier is not valid.</exception>
    public CodeInterpreterPlugin(
        ICodeInterpreter codeInterpreter,
        ILogger<CodeInterpreterPlugin> logger,
        string sessionId)
    {
        ArgumentNullException.ThrowIfNull(codeInterpreter);
        ArgumentNullException.ThrowIfNull(logger);
        SessionIdentifier.Validate(sessionId, nameof(sessionId));

        _codeInterpreter = codeInterpreter;
        _logger = logger;
        _sessionId = sessionId;
    }

    /// <summary>
    /// Returns the functions provided by this plugin.
    /// </summary>
    /// <returns>The <c>ExecuteCode</c> and <c>ListFiles</c> tools.</returns>
    public IEnumerable<AITool> AsAITools()
    {
        yield return AIFunctionFactory.Create(ExecuteCodeAsync, name: "ExecuteCode", description: ExecuteCodeDescription);
        yield return AIFunctionFactory.Create(
            ListFilesAsync,
            name: "ListFiles",
            description: "Lists the files and directories of the code execution environment (/mnt/data) as JSON.");
    }

    // Maps service and resilience failures to a short JSON result the model can read.
    // Policy: failures that originate from the sessions client or response parsing are mapped to a
    // generic result (no exception text, URLs or tokens). A cancellation requested by the caller is
    // never swallowed. ObjectDisposedException, OutOfMemoryException, argument exceptions from host
    // misuse and any other unmapped exception propagate to the host.
    private static string? ToolError(Exception exception, CancellationToken cancellationToken)
    {
        var (error, message) = exception switch
        {
            SessionsException e => (
                e.ErrorCode ?? nameof(SessionsException),
                Truncate(e.ErrorMessage is { Length: > 0 } detail
                    ? $"The sessions service returned {(int?)e.StatusCode} ({e.StatusCode}): {detail}"
                    : $"The sessions service returned {(int?)e.StatusCode} ({e.StatusCode}).")),
            TimeoutRejectedException => ("Timeout", "The sessions service did not respond in time."),
            BrokenCircuitException => ("CircuitOpen", "The sessions service is temporarily unavailable."),
            AuthenticationFailedException => ("AuthenticationFailed", "A token for the sessions service could not be acquired."),
            JsonException => ("InvalidResponse", "The sessions service returned an unreadable response."),
            (InvalidOperationException and not ObjectDisposedException) or NotSupportedException => ("InvalidOperation", "The sessions service returned a response the client could not process."),
            HttpRequestException e => (nameof(HttpRequestException), $"The request to the sessions service failed ({e.HttpRequestError})."),
            OperationCanceledException when !cancellationToken.IsCancellationRequested => ("Canceled", "The request to the sessions service was canceled."),
            _ => ((string?)null, (string?)null)
        };

        return error is null ? null : JsonSerializer.Serialize(new { error, message });
    }

    private static string Truncate(string value)
        => value.Length <= MaxMessageLength ? value : value[..MaxMessageLength];

    private async Task<string> ExecuteCodeAsync(
        [Description("The valid Python code to execute.")] string code,
        CancellationToken cancellationToken)
    {
        LogCode(_logger, _sessionId, code, null);

        var request = new CodeExecutionRequest
        {
            SessionId = _sessionId,
            Code = code,
            SanitizeInput = true
        };

        try
        {
            var result = await _codeInterpreter.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
            var output = result.ToString();
            LogResult(_logger, _sessionId, output, null);
            return output;
        }
        catch (Exception e) when (ToolError(e, cancellationToken) is { } error)
        {
            LogToolError(_logger, _sessionId, e.GetType().Name, null);
            return error;
        }
    }

    private async Task<string> ListFilesAsync(
        [Description("Optional directory to list, relative to /mnt/data.")] string? path = null,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<RemoteFileMetadata> files;
        try
        {
            files = await _codeInterpreter.ListFilesAsync(
                new FileListRequest { SessionId = _sessionId, Path = path },
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (ToolError(e, cancellationToken) is { } error)
        {
            LogToolError(_logger, _sessionId, e.GetType().Name, null);
            return error;
        }

        return JsonSerializer.Serialize(files.Select(file => new
        {
            name = file.Name,
            type = file.Type,
            sizeInBytes = file.SizeInBytes,
            fullPath = file.FullPath
        }));
    }
}
