using Moedim.ACA.Sessions.Models;

namespace Moedim.ACA.Sessions;

/// <summary>
/// Defines methods for interpreting and executing code snippets.
/// </summary>
public interface ICodeInterpreter
{
    /// <summary>
    /// Executes the provided Python code asynchronously.
    /// </summary>
    /// <param name="req"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<CodeExecutionResult> ExecuteAsync(
        CodeExecutionRequest req,
        CancellationToken cancellationToken);

    /// <summary>
    /// Downloads a file from the `/mnt/data` directory from the session asynchronously.
    /// </summary>
    /// <param name="req"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<FileDownloadResult> DownloadFileAsync(
        FileDownloadRequest req,
        CancellationToken cancellationToken);

    /// <summary>
    /// Lists files in the session files or directories in the `/mnt/data` directory asynchronously.
    /// </summary>
    /// <param name="sessionId"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<IReadOnlyList<RemoteFileMetadata>> ListFilesAsync(
        string sessionId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Uploads a file to the `/mnt/data` directory in the session asynchronously.
    /// </summary>
    /// <param name="req"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<FileUploadResult> UploadFileAsync(
        FileUploadRequest req,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets the state of an execution.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="executionId">The execution id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The execution result.</returns>
    Task<CodeExecutionResult> GetExecutionAsync(
        string sessionId,
        string executionId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Polls an execution until its status is final.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="executionId">The execution id.</param>
    /// <param name="pollInterval">The delay between polls; one second when null.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The final execution result.</returns>
    Task<CodeExecutionResult> WaitForExecutionAsync(
        string sessionId,
        string executionId,
        TimeSpan? pollInterval,
        CancellationToken cancellationToken);

    /// <summary>
    /// Lists files of a session, optionally in a directory and recursively, following all pages.
    /// </summary>
    /// <param name="req">The list request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files.</returns>
    Task<IReadOnlyList<RemoteFileMetadata>> ListFilesAsync(
        FileListRequest req,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets the metadata of a file.
    /// </summary>
    /// <param name="req">The file request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file metadata.</returns>
    Task<RemoteFileMetadata> GetFileMetadataAsync(
        FileDownloadRequest req,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a file from the session.
    /// </summary>
    /// <param name="req">The delete request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task DeleteFileAsync(
        FileDeleteRequest req,
        CancellationToken cancellationToken);
}
