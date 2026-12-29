using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Moedim.ACA.Sessions.Models;

namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// Runs commands in shell session pools.
/// </summary>
/// <param name="httpClient">The sessions HTTP client.</param>
public sealed class ShellInterpreter(ISessionsHttpClient httpClient) : IShellInterpreter
{
    /// <inheritdoc/>
    public async Task<ShellExecutionResult> ExecuteAsync(ShellExecutionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.SessionId);

        var shellCommand = string.IsNullOrWhiteSpace(request.ShellCommand) ? null : request.ShellCommand;
        var hasArgs = request.ExecCommandAndArgs is { Count: > 0 };
        if (hasArgs == (shellCommand is not null))
        {
            throw new ArgumentException("Set exactly one of ShellCommand and ExecCommandAndArgs.", nameof(request));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(request.TimeoutInSeconds, 1, nameof(request));

        var body = new Body
        {
            ShellCommand = shellCommand,
            ExecCommandAndArgs = hasArgs ? request.ExecCommandAndArgs : null,
            Stdin = request.Stdin,
            TimeoutInSeconds = request.TimeoutInSeconds,
            OutputStreamsMaxLength = request.OutputStreamsMaxLength
        };

        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        var message = new SessionsRequest
        {
            Method = HttpMethod.Post,
            Path = "executions",
            SessionId = request.SessionId,
            Content = content
        };
        message.Headers[ExecutionTimeouts.HeaderName] = request.TimeoutInSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (!string.IsNullOrEmpty(request.OperationId))
        {
            message.Headers["operation-id"] = request.OperationId;
        }

        using var response = await httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false);
        var wire = await SessionsResponse.ReadAsync<Response>(response, cancellationToken).ConfigureAwait(false);

        return new ShellExecutionResult
        {
            Id = wire.Id,
            Identifier = wire.Identifier,
            Status = wire.Status,
            StdOut = wire.Result?.StdOut,
            StdErr = wire.Result?.StdErr,
            ExecutionTimeInMilliseconds = wire.Result?.ExecutionTimeInMilliseconds,
            Error = wire.Error,
            OperationId = GetHeader(response, "operation-id"),
            OperationLocation = Uri.TryCreate(GetHeader(response, "Operation-Location"), UriKind.RelativeOrAbsolute, out var location)
                ? location
                : null
        };
    }

    private static string? GetHeader(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private sealed class Body
    {
        [JsonPropertyName("shellCommand")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ShellCommand { get; init; }

        [JsonPropertyName("execCommandAndArgs")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? ExecCommandAndArgs { get; init; }

        [JsonPropertyName("stdin")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Stdin { get; init; }

        [JsonPropertyName("timeoutInSeconds")]
        public int TimeoutInSeconds { get; init; }

        [JsonPropertyName("outputStreamsMaxLength")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? OutputStreamsMaxLength { get; init; }
    }

    private sealed class Response
    {
        [JsonPropertyName("id")]
        public required string Id { get; init; }

        [JsonPropertyName("identifier")]
        public string? Identifier { get; init; }

        [JsonPropertyName("status")]
        public required string Status { get; init; }

        [JsonPropertyName("result")]
        public Output? Result { get; init; }

        [JsonPropertyName("error")]
        public SessionsError? Error { get; init; }
    }

    private sealed class Output
    {
        [JsonPropertyName("stdout")]
        public string? StdOut { get; init; }

        [JsonPropertyName("stderr")]
        public string? StdErr { get; init; }

        [JsonPropertyName("executionTimeInMilliseconds")]
        public long? ExecutionTimeInMilliseconds { get; init; }
    }
}
