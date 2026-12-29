using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Moedim.ACA.Sessions.Models;

namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// Interpreter for executing code snippets.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="CodeInterpreter"/> class.
/// </remarks>
/// <param name="httpClient"></param>
/// <param name="logger"></param>
public sealed class CodeInterpreter(
    ISessionsHttpClient httpClient,
    ILogger<CodeInterpreter> logger) : ICodeInterpreter
{
    private const int MaxTimeoutInSeconds = 220;

    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(1);

    private static readonly Action<ILogger, string, string, Exception?> LogExecuting = LoggerMessage.Define<string, string>(LogLevel.Trace, new EventId(1, nameof(ExecuteAsync)), "Executing code in session {SessionId} Python Code: {Code}");
    private static readonly Action<ILogger, string, string, Exception?> LogDownloading = LoggerMessage.Define<string, string>(LogLevel.Trace, new EventId(2, nameof(DownloadFileAsync)), "Downloading file {RemoteFileName} from session {SessionId}");
    private static readonly Action<ILogger, string, Exception?> LogListing = LoggerMessage.Define<string>(LogLevel.Trace, new EventId(3, nameof(ListFilesAsync)), "Listing files in session {SessionId}");
    private static readonly Action<ILogger, string, string, Exception?> LogUploading = LoggerMessage.Define<string, string>(LogLevel.Trace, new EventId(4, nameof(UploadFileAsync)), "Uploading file {FileName} to session {SessionId}");
    private static readonly Action<ILogger, string, string, Exception?> LogDeleting = LoggerMessage.Define<string, string>(LogLevel.Trace, new EventId(5, nameof(DeleteFileAsync)), "Deleting file {RemoteFileName} from session {SessionId}");

    /// <inheritdoc/>
    public async Task<CodeExecutionResult> ExecuteAsync(
        CodeExecutionRequest req,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(req);
        ArgumentException.ThrowIfNullOrEmpty(req.SessionId);
        ArgumentOutOfRangeException.ThrowIfLessThan(req.TimeoutInSeconds, 1, nameof(req));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(req.TimeoutInSeconds, MaxTimeoutInSeconds, nameof(req));

        var code = req.Code;
        LogExecuting(logger, req.SessionId, code, null);

        var requestBody = new CodeExecutionProperties(
            code,
            timeoutInSeconds: req.TimeoutInSeconds,
            codeInputType: req.CodeInputType,
            codeExecutionType: req.CodeExecutionType)
        {
            OutputStreamsMaxLength = req.OutputStreamsMaxLength,
            ReturnJupyterFormatExecutionResult = req.ReturnJupyterFormatExecutionResult,
            UseEmptyKernel = req.UseEmptyKernel
        };

        var request = new SessionsRequest
        {
            Method = HttpMethod.Post,
            Path = "executions",
            SessionId = req.SessionId,
            Content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json")
        };

        request.Headers[ExecutionTimeouts.HeaderName] = req.TimeoutInSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (!string.IsNullOrEmpty(req.OperationId))
        {
            request.Headers["operation-id"] = req.OperationId;
        }

        using var content = request.Content;
        return await SendForExecutionAsync(request, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task<CodeExecutionResult> GetExecutionAsync(
        string sessionId,
        string executionId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        var request = new SessionsRequest
        {
            Method = HttpMethod.Get,
            Path = $"executions/{EscapeSegment(executionId, nameof(executionId))}",
            SessionId = sessionId
        };

        return SendForExecutionAsync(request, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<CodeExecutionResult> WaitForExecutionAsync(
        string sessionId,
        string executionId,
        TimeSpan? pollInterval,
        CancellationToken cancellationToken)
    {
        if (pollInterval is { } interval && interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(pollInterval), interval, "The poll interval must be greater than zero.");
        }

        while (true)
        {
            var result = await GetExecutionAsync(sessionId, executionId, cancellationToken).ConfigureAwait(false);
            if (CodeExecutionStatus.IsTerminal(result.Status))
            {
                return result;
            }

            await Task.Delay(pollInterval ?? DefaultPollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public async Task<FileDownloadResult> DownloadFileAsync(
        FileDownloadRequest req,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(req);
        LogDownloading(logger, req.RemoteFileName, req.SessionId, null);

        var request = FileRequest(HttpMethod.Get, req.SessionId, req.RemoteFileName, "/content", req.Path);
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

        var fileContents = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);

        return new FileDownloadResult
        {
            FileContents = fileContents,
            RemoteFileName = req.RemoteFileName
        };
    }

    /// <inheritdoc/>
    public async Task<RemoteFileMetadata> GetFileMetadataAsync(
        FileDownloadRequest req,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(req);

        var request = FileRequest(HttpMethod.Get, req.SessionId, req.RemoteFileName, string.Empty, req.Path);
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

        return await SessionsResponse.ReadAsync<RemoteFileMetadata>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task DeleteFileAsync(
        FileDeleteRequest req,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(req);
        LogDeleting(logger, req.RemoteFileName, req.SessionId, null);

        var request = FileRequest(HttpMethod.Delete, req.SessionId, req.RemoteFileName, string.Empty, req.Path);
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<RemoteFileMetadata>> ListFilesAsync(
        string sessionId,
        CancellationToken cancellationToken)
        => ListFilesAsync(new FileListRequest { SessionId = sessionId }, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RemoteFileMetadata>> ListFilesAsync(
        FileListRequest req,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(req);
        ArgumentException.ThrowIfNullOrEmpty(req.SessionId);
        LogListing(logger, req.SessionId, null);

        var files = new List<RemoteFileMetadata>();
        var pages = new PageGuard();
        Uri? nextLink = null;
        do
        {
            var request = new SessionsRequest
            {
                Method = HttpMethod.Get,
                Path = "files",
                SessionId = req.SessionId,
                AbsoluteUri = nextLink
            };

            // A next link already carries the filters of the first request.
            if (nextLink is null)
            {
                request.Query["path"] = NullIfEmpty(req.Path);
                request.Query["recursive"] = req.Recursive ? "true" : null;
            }

            using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            (var page, nextLink) = await SessionsResponse
                .ReadPageAsync<RemoteFileMetadata>(response, "value", cancellationToken).ConfigureAwait(false);
            files.AddRange(page);
            pages.Next(nextLink);
        }
        while (nextLink is not null);

        return files;
    }

    /// <inheritdoc/>
    public async Task<FileUploadResult> UploadFileAsync(
        FileUploadRequest req,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(req);
        ArgumentException.ThrowIfNullOrEmpty(req.SessionId);
        LogUploading(logger, req.FileName, req.SessionId, null);

        using var fileContent = new ByteArrayContent(req.FileContent);

        using var multipartFormDataContent = new MultipartFormDataContent()
        {
            { fileContent, "file", req.FileName },
        };

        var request = new SessionsRequest
        {
            Method = HttpMethod.Post,
            Path = "files",
            SessionId = req.SessionId,
            Content = multipartFormDataContent
        };
        request.Query["path"] = NullIfEmpty(req.Path);

        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

        return new FileUploadResult
        {
            FileMetadata = await SessionsResponse.ReadAsync<RemoteFileMetadata>(response, cancellationToken).ConfigureAwait(false)
        };
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static string EscapeSegment(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, paramName);

        // Dot segments survive escaping and would be collapsed into another path.
        if (value is "." or "..")
        {
            throw new ArgumentException("The value cannot be '.' or '..'.", paramName);
        }

        return Uri.EscapeDataString(value);
    }

    private static SessionsRequest FileRequest(HttpMethod method, string sessionId, string fileName, string suffix, string? directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        var request = new SessionsRequest
        {
            Method = method,
            Path = $"files/{EscapeSegment(fileName, nameof(fileName))}{suffix}",
            SessionId = sessionId
        };
        request.Query["path"] = NullIfEmpty(directory);
        return request;
    }

    private static string? GetHeader(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private async Task<CodeExecutionResult> SendForExecutionAsync(SessionsRequest request, CancellationToken cancellationToken)
    {
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

        var result = await SessionsResponse.ReadAsync<CodeExecutionResult>(response, cancellationToken).ConfigureAwait(false);
        result.OperationId = GetHeader(response, "operation-id");
        result.OperationLocation = Uri.TryCreate(GetHeader(response, "Operation-Location"), UriKind.RelativeOrAbsolute, out var location)
            ? location
            : null;
        return result;
    }
}
