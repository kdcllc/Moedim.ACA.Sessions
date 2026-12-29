using System.Net;
using System.Text.Json;
using Azure.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moedim.ACA.Sessions.Agents;
using Moedim.ACA.Sessions.Models;
using Moq;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Moedim.ACA.Sessions.UnitTest.Agents;

public class CodeInterpreterPluginTests
{
    private const string SessionId = "session-1234";

    private readonly Mock<ICodeInterpreter> _interpreter = new(MockBehavior.Strict);

    public static TheoryData<Exception, string> ToolFailures => new()
    {
        { new SessionsException("Request GET /x failed.", HttpStatusCode.Forbidden, "AuthFailed", "denied"), "AuthFailed" },
        { new SessionsException("Request GET /x failed.", HttpStatusCode.InternalServerError), nameof(SessionsException) },
        { new TimeoutRejectedException("timed out"), "Timeout" },
        { new BrokenCircuitException("open"), "CircuitOpen" },
        { new HttpRequestException(HttpRequestError.ConnectionError, "boom"), nameof(HttpRequestException) },
        { new OperationCanceledException("inner timeout"), "Canceled" },
        { new AuthenticationFailedException("x"), "AuthenticationFailed" },
        { new CredentialUnavailableException("x"), "AuthenticationFailed" },
        { new JsonException("x"), "InvalidResponse" }
    };

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("has space")]
    [InlineData("a/b?c=d")]
    public void Constructor_InvalidSessionId_Throws(string? sessionId)
    {
        var exception = Assert.ThrowsAny<ArgumentException>(() => CreatePlugin(sessionId!));

        Assert.Equal("sessionId", exception.ParamName);
    }

    [Fact]
    public async Task ExecuteCode_Invoked_SendsBoundSessionIdAndSanitizesInput()
    {
        CodeExecutionRequest? sent = null;
        _interpreter.Setup(i => i.ExecuteAsync(It.IsAny<CodeExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CodeExecutionRequest, CancellationToken>((request, _) => sent = request)
            .ReturnsAsync(new CodeExecutionResult { Id = "exec-1", Status = "Succeeded" });

        var output = await Tool(CreatePlugin(SessionId), "ExecuteCode")
            .InvokeAsync(new AIFunctionArguments { ["code"] = "```python\nprint(1)\n```" });

        Assert.NotNull(sent);
        Assert.Equal(SessionId, sent.SessionId);
        Assert.True(sent.SanitizeInput);
        Assert.Equal("print(1)", sent.Code);
        Assert.Contains("exec-1", output!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListFiles_Invoked_MapsResultsForBoundSession()
    {
        FileListRequest? sent = null;
        var metadata = new RemoteFileMetadata
        {
            Name = "a.csv",
            Type = "File",
            SizeInBytes = 42,
            Directory = "out",
            LastModifiedAt = DateTimeOffset.UnixEpoch
        };
        _interpreter.Setup(i => i.ListFilesAsync(It.IsAny<FileListRequest>(), It.IsAny<CancellationToken>()))
            .Callback<FileListRequest, CancellationToken>((request, _) => sent = request)
            .ReturnsAsync([metadata]);

        var output = await Tool(CreatePlugin(SessionId), "ListFiles")
            .InvokeAsync(new AIFunctionArguments { ["path"] = "out" });

        Assert.NotNull(sent);
        Assert.Equal(SessionId, sent.SessionId);
        Assert.Equal("out", sent.Path);

        using var json = JsonDocument.Parse(output!.ToString()!);
        var file = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal("a.csv", file.GetProperty("name").GetString());
        Assert.Equal("File", file.GetProperty("type").GetString());
        Assert.Equal(42, file.GetProperty("sizeInBytes").GetInt64());
        Assert.Equal("/mnt/data/out/a.csv", file.GetProperty("fullPath").GetString());
    }

    [Fact]
    public void AsAITools_Always_ExposesOnlyExecuteCodeAndListFilesWithoutSessionId()
    {
        var tools = CreatePlugin(SessionId).AsAITools().Cast<AIFunction>().ToList();

        Assert.Equal(["ExecuteCode", "ListFiles"], tools.Select(t => t.Name));
        Assert.Equal(["code"], Parameters(tools[0]));
        Assert.Equal(["path"], Parameters(tools[1]));
    }

    [Fact]
    public async Task Create_ResolvedFromDependencyInjection_BindsPluginToGivenSessionId()
    {
        CodeExecutionRequest? sent = null;
        _interpreter.Setup(i => i.ExecuteAsync(It.IsAny<CodeExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CodeExecutionRequest, CancellationToken>((request, _) => sent = request)
            .ReturnsAsync(new CodeExecutionResult { Id = "exec-1", Status = "Succeeded" });

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddLogging();
        services.AddScoped(_ => _interpreter.Object);
        services.AddAIAgentsACASessions();

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ICodeInterpreterPluginFactory>();

        await Tool(factory.Create("other-session"), "ExecuteCode")
            .InvokeAsync(new AIFunctionArguments { ["code"] = "1" });

        Assert.Equal("other-session", sent?.SessionId);
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(CodeInterpreterPlugin));
    }

    [Theory]
    [MemberData(nameof(ToolFailures))]
    public async Task ExecuteCode_OnServiceFailure_ReturnsJsonError(Exception failure, string expectedError)
    {
        _interpreter.Setup(i => i.ExecuteAsync(It.IsAny<CodeExecutionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);

        var output = await Tool(CreatePlugin(SessionId), "ExecuteCode")
            .InvokeAsync(new AIFunctionArguments { ["code"] = "1" });

        AssertJsonError(output, expectedError);
    }

    [Theory]
    [MemberData(nameof(ToolFailures))]
    public async Task ListFiles_OnServiceFailure_ReturnsJsonError(Exception failure, string expectedError)
    {
        _interpreter.Setup(i => i.ListFilesAsync(It.IsAny<FileListRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);

        var output = await Tool(CreatePlugin(SessionId), "ListFiles")
            .InvokeAsync(new AIFunctionArguments());

        AssertJsonError(output, expectedError);
    }

    [Fact]
    public async Task ExecuteCode_WhenCallerCancels_ThrowsOperationCanceled()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        _interpreter.Setup(i => i.ExecuteAsync(It.IsAny<CodeExecutionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await Tool(CreatePlugin(SessionId), "ExecuteCode")
                .InvokeAsync(new AIFunctionArguments { ["code"] = "1" }, cts.Token));
    }

    [Fact]
    public async Task ExecuteCode_OnInvalidOperation_ReturnsJsonError()
    {
        _interpreter.Setup(i => i.ExecuteAsync(It.IsAny<CodeExecutionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("https://secret.example/next"));

        var output = await Tool(CreatePlugin(SessionId), "ExecuteCode")
            .InvokeAsync(new AIFunctionArguments { ["code"] = "1" });

        AssertJsonError(output, "InvalidOperation");
        Assert.DoesNotContain("secret.example", output!.ToString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListFiles_OnInvalidOperation_ReturnsJsonError()
    {
        _interpreter.Setup(i => i.ListFilesAsync(It.IsAny<FileListRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("https://secret.example/next"));

        var output = await Tool(CreatePlugin(SessionId), "ListFiles")
            .InvokeAsync(new AIFunctionArguments());

        AssertJsonError(output, "InvalidOperation");
        Assert.DoesNotContain("secret.example", output!.ToString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolError_DoesNotLeakMessageDetails()
    {
        const string Secret = "eyJhbGciOiJSUzI1NiJ9.token-abc123";
        _interpreter.Setup(i => i.ExecuteAsync(It.IsAny<CodeExecutionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException($"Bad link https://secret.example/next?identifier=x Bearer {Secret}"));

        var output = await Tool(CreatePlugin(SessionId), "ExecuteCode")
            .InvokeAsync(new AIFunctionArguments { ["code"] = "1" });

        var text = output!.ToString()!;
        AssertJsonError(output, "InvalidOperation");
        Assert.DoesNotContain("secret.example", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolError_NotSupportedException_ReturnsInvalidOperation()
    {
        _interpreter.Setup(i => i.ExecuteAsync(It.IsAny<CodeExecutionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotSupportedException("secret detail"));

        var output = await Tool(CreatePlugin(SessionId), "ExecuteCode")
            .InvokeAsync(new AIFunctionArguments { ["code"] = "1" });

        AssertJsonError(output, "InvalidOperation");
        Assert.DoesNotContain("secret detail", output!.ToString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteCode_OnUnmappedFatal_Throws()
    {
        _interpreter.Setup(i => i.ExecuteAsync(It.IsAny<CodeExecutionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ObjectDisposedException("interpreter"));

        await Assert.ThrowsAsync<ObjectDisposedException>(
            async () => await Tool(CreatePlugin(SessionId), "ExecuteCode")
                .InvokeAsync(new AIFunctionArguments { ["code"] = "1" }));
    }

    private static void AssertJsonError(object? output, string expectedError)
    {
        var text = output!.ToString()!;
        using var json = JsonDocument.Parse(text);
        Assert.Equal(expectedError, json.RootElement.GetProperty("error").GetString());
        Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("message").GetString()));
        Assert.DoesNotContain(" at ", text, StringComparison.Ordinal);
    }

    private static AIFunction Tool(CodeInterpreterPlugin plugin, string name)
        => plugin.AsAITools().Cast<AIFunction>().Single(t => t.Name == name);

    private static IEnumerable<string> Parameters(AIFunction function)
        => function.JsonSchema.GetProperty("properties").EnumerateObject().Select(p => p.Name);

    private CodeInterpreterPlugin CreatePlugin(string sessionId)
        => new(_interpreter.Object, NullLogger<CodeInterpreterPlugin>.Instance, sessionId);
}
