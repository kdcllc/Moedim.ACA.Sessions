namespace Moedim.ACA.Sessions.Models;

/// <summary>
/// The known execution status values.
/// </summary>
public static class CodeExecutionStatus
{
    /// <summary>The execution has not started.</summary>
    public const string NotStarted = "NotStarted";

    /// <summary>The execution is running.</summary>
    public const string Running = "Running";

    /// <summary>The execution succeeded.</summary>
    public const string Succeeded = "Succeeded";

    /// <summary>The execution failed.</summary>
    public const string Failed = "Failed";

    /// <summary>The execution was canceled.</summary>
    public const string Canceled = "Canceled";

    /// <summary>
    /// Determines whether the status is final.
    /// </summary>
    /// <param name="status">The status value.</param>
    /// <returns><see langword="true"/> for succeeded, failed or canceled.</returns>
    public static bool IsTerminal(string? status)
        => string.Equals(status, Succeeded, StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, Failed, StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, Canceled, StringComparison.OrdinalIgnoreCase);
}
