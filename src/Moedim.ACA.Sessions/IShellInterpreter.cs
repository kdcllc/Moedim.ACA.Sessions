using Moedim.ACA.Sessions.Models;

namespace Moedim.ACA.Sessions;

/// <summary>
/// Runs commands in shell session pools. The file APIs of <see cref="ICodeInterpreter"/> work with these pools too.
/// </summary>
public interface IShellInterpreter
{
    /// <summary>
    /// Runs a command and waits for its result. A non-zero exit code does not throw.
    /// </summary>
    /// <param name="request">The command to run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result of the command.</returns>
    /// <exception cref="ArgumentException">Not exactly one of the two command forms is set.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The timeout is less than 1.</exception>
    /// <exception cref="SessionsException">The service returned a non-success status code.</exception>
    Task<ShellExecutionResult> ExecuteAsync(ShellExecutionRequest request, CancellationToken cancellationToken);
}
