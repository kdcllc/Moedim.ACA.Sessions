using System.Globalization;
using System.Net;
using System.Text.Json;
using Azure.Core;
using Moedim.ACA.Sessions.Impl;
using Moedim.ACA.Sessions.Models;
using Moedim.ACA.Sessions.Options;
using Moq;

namespace Moedim.ACA.Sessions.UnitTest.Impl;

public sealed class ShellInterpreterTests : IDisposable
{
    private const string Json = """{"id":"e1","identifier":"session1","status":"0","result":{"stdout":"out","stderr":"err","executionTimeInMilliseconds":12}}""";

    private readonly Mock<IAzureTokenProvider> _tokens = new();
    private readonly FakeHttpMessageHandler _handler;
    private readonly HttpClient _httpClient;
    private Func<HttpResponseMessage> _respond = () => FakeHttpMessageHandler.Json(Json);

    public ShellInterpreterTests()
    {
        _tokens.Setup(x => x.GetTokenAsync(It.IsAny<string[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccessToken("secret-token", DateTimeOffset.UtcNow.AddHours(1)));
        _handler = new FakeHttpMessageHandler(_ => _respond());
        _httpClient = new HttpClient(_handler);
    }

    private ShellInterpreter Interpreter => new(new SessionsHttpClient(
        _httpClient,
        Microsoft.Extensions.Options.Options.Create(new SessionsHttpClientOptions { Endpoint = new Uri("https://pool.example.com/p/") }),
        _tokens.Object,
        new NoOpLogger<SessionsHttpClient>()));

    public void Dispose()
    {
        _httpClient.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task ExecuteAsync_WithShellCommand_SendsOnlyShellFields()
    {
        var result = await Interpreter.ExecuteAsync(new ShellExecutionRequest { SessionId = "session1", ShellCommand = "ls" }, CancellationToken.None);

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("/p/executions?identifier=session1&api-version=2025-10-02-preview", sent.Uri.PathAndQuery);
        Assert.Equal("""{"shellCommand":"ls","timeoutInSeconds":100}""", sent.Body);
        Assert.False(sent.Headers.ContainsKey("operation-id"));
        Assert.Equal(("e1", "session1", "out", "err", 12L), (result.Id, result.Identifier, result.StdOut, result.StdErr, result.ExecutionTimeInMilliseconds));
        Assert.True(result.Succeeded);
        Assert.Null(result.OperationId);
        Assert.Null(result.OperationLocation);
    }

    [Fact]
    public async Task ExecuteAsync_WithArgsAndOptions_SendsThemAll()
    {
        await Interpreter.ExecuteAsync(
            new ShellExecutionRequest
            {
                SessionId = "session1",
                ShellCommand = "   ",
                ExecCommandAndArgs = ["cat", "-"],
                Stdin = "hi",
                TimeoutInSeconds = 600,
                OutputStreamsMaxLength = 10,
                OperationId = "op-1"
            },
            CancellationToken.None);

        var sent = Assert.Single(_handler.Requests);
        Assert.Equal("""{"execCommandAndArgs":["cat","-"],"stdin":"hi","timeoutInSeconds":600,"outputStreamsMaxLength":10}""", sent.Body);
        Assert.Equal("op-1", sent.Headers["operation-id"]);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData(null, new string[0])]
    [InlineData("ls", new[] { "ls" })]
    public async Task ExecuteAsync_NotExactlyOneCommand_ThrowsWithoutSending(string? command, IReadOnlyList<string>? args)
    {
        var request = new ShellExecutionRequest { SessionId = "session1", ShellCommand = command, ExecCommandAndArgs = args };

        await Assert.ThrowsAsync<ArgumentException>(() => Interpreter.ExecuteAsync(request, CancellationToken.None));

        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task ExecuteAsync_TimeoutBelowOne_Throws()
    {
        var request = new ShellExecutionRequest { SessionId = "session1", ShellCommand = "ls", TimeoutInSeconds = 0 };

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Interpreter.ExecuteAsync(request, CancellationToken.None));

        Assert.Empty(_handler.Requests);
    }

    [Theory]
    [InlineData("0", 0, true)]
    [InlineData("127", 127, false)]
    [InlineData("-1", -1, false)]
    [InlineData("Succeeded", null, false)]
    [InlineData("1.5", null, false)]
    public void ExitCode_IsParsedFromStatus(string status, int? expected, bool succeeded)
    {
        var result = new ShellExecutionResult { Id = "e1", Status = status };

        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(succeeded, result.Succeeded);
    }

    [Fact]
    public void ExitCode_IgnoresCurrentCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "~";
        try
        {
            CultureInfo.CurrentCulture = culture;

            Assert.Equal(-2, new ShellExecutionResult { Id = "e1", Status = "-2" }.ExitCode);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task ExecuteAsync_ReadsOperationHeaders()
    {
        _respond = () =>
        {
            var response = FakeHttpMessageHandler.Json(Json);
            response.Headers.Add("operation-id", "op-9");
            response.Headers.Add("Operation-Location", "https://pool.example.com/p/executions/e1");
            return response;
        };

        var result = await Interpreter.ExecuteAsync(new ShellExecutionRequest { SessionId = "session1", ShellCommand = "ls" }, CancellationToken.None);

        Assert.Equal("op-9", result.OperationId);
        Assert.Equal(new Uri("https://pool.example.com/p/executions/e1"), result.OperationLocation);
        Assert.DoesNotContain("op-9", JsonSerializer.Serialize(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_NonSuccess_ThrowsSessionsException()
    {
        _respond = () => FakeHttpMessageHandler.Json("""{"error":{"code":"Bad","message":"m"}}""", HttpStatusCode.BadRequest);

        var error = await Assert.ThrowsAsync<SessionsException>(
            () => Interpreter.ExecuteAsync(new ShellExecutionRequest { SessionId = "session1", ShellCommand = "ls" }, CancellationToken.None));

        Assert.Equal("Bad", error.ErrorCode);
    }
}
