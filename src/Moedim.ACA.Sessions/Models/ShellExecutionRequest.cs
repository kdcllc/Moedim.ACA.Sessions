namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// Represents a request to run a command in a shell session pool.
/// Set exactly one of <see cref="ShellCommand"/> and <see cref="ExecCommandAndArgs"/>.
/// </summary>
public sealed class ShellExecutionRequest
{
    /// <summary>
    /// Gets or sets the unique session identifier.
    /// </summary>
    public required string SessionId { get; set; }

    /// <summary>
    /// Gets or sets the command run in Bash. A blank value counts as not set.
    /// </summary>
    public string? ShellCommand { get; set; }

    /// <summary>
    /// Gets or sets the program and its arguments. An empty list counts as not set.
    /// </summary>
    public IReadOnlyList<string>? ExecCommandAndArgs { get; set; }

    /// <summary>
    /// Gets or sets the standard input of the command.
    /// </summary>
    public string? Stdin { get; set; }

    /// <summary>
    /// Gets or sets the timeout in seconds, at least 1 and at most <c>SessionsHttpClientOptions.MaxExecutionTimeout</c>
    /// (60 minutes by default). The HTTP client registered by <c>AddSessionsHttpClient</c> waits for this timeout plus 30 seconds.
    /// </summary>
    public int TimeoutInSeconds { get; set; } = 100;

    /// <summary>
    /// Gets or sets the maximum length of the output streams. The service default is 4096.
    /// </summary>
    public int? OutputStreamsMaxLength { get; set; }

    /// <summary>
    /// Gets or sets the optional client operation id, sent as the <c>operation-id</c> header.
    /// </summary>
    public string? OperationId { get; set; }
}
