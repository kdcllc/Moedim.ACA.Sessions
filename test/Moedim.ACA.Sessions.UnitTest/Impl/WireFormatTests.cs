using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Moedim.ACA.Sessions.Impl;
using Moedim.ACA.Sessions.Models;
using Moedim.ACA.Sessions.Options;
using Moq;

namespace Moedim.ACA.Sessions.UnitTest.Impl;

// Drives the services through the real SessionsHttpClient against a fake handler.
public sealed class WireFormatTests : IDisposable
{
    private const string Base = "https://pool.example.com/subscriptions/s/resourceGroups/r/sessionPools/p/";
    private const string BasePath = "/subscriptions/s/resourceGroups/r/sessionPools/p/";
    private const string Common = "identifier=session1&api-version=2025-10-02-preview";
    private const string FileJson = """{"name":"a b.txt","type":"file","sizeInBytes":5000000000,"lastModifiedAt":"2026-01-02T03:04:05Z","directory":"sub"}""";
    private const string ExecutionJson = """{"id":"e1","status":"Succeeded"}""";

    private readonly Mock<IAzureTokenProvider> _tokens = new();
    private readonly SessionsHttpClientOptions _options = new() { Endpoint = new Uri(Base) };
    private readonly Queue<HttpResponseMessage> _responses = new();
    private readonly FakeHttpMessageHandler _handler;
    private readonly HttpClient _httpClient;

    public WireFormatTests()
    {
        _tokens.Setup(x => x.GetTokenAsync(It.IsAny<string[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccessToken("secret-token", DateTimeOffset.UtcNow.AddHours(1)));
        _handler = new FakeHttpMessageHandler(_ => _responses.Dequeue());
        _httpClient = new HttpClient(_handler);
    }

    private SessionsHttpClient Client => new(
        _httpClient,
        Microsoft.Extensions.Options.Options.Create(_options),
        _tokens.Object,
        new NoOpLogger<SessionsHttpClient>());

    private CodeInterpreter Interpreter => new(Client, new NoOpLogger<CodeInterpreter>());

    private SessionManager Manager => new(Client);

    public void Dispose()
    {
        _httpClient.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task ExecuteAsync_WithDefaults_PostsFlatBodyWithoutNullFields()
    {
        Enqueue(ExecutionJson);

        await Interpreter.ExecuteAsync(new CodeExecutionRequest { SessionId = "session1", Code = "x = 1" }, CancellationToken.None);

        AssertRequest(HttpMethod.Post, "executions?" + Common);
        Assert.Equal(
            """{"codeInputType":"Inline","executionType":"Synchronous","timeoutInSeconds":100,"code":"x = 1"}""",
            _handler.Requests[0].Body);
        Assert.Equal("Bearer secret-token", _handler.Requests[0].Headers["Authorization"]);
        Assert.False(_handler.Requests[0].Headers.ContainsKey("operation-id"));
    }

    [Fact]
    public async Task ExecuteAsync_WithOptions_SendsThemAndReadsResponseHeaders()
    {
        var response = FakeHttpMessageHandler.Json(
            """{"id":"e1","identifier":"session1","executionType":"Asynchronous","status":"Running","result":{"executionResult":{"a":[1]},"executionTimeInMilliseconds":12},"error":{"code":"c","message":"m","target":"t"}}""",
            HttpStatusCode.Accepted);
        response.Headers.Add("Operation-Location", Base + "executions/e1");
        response.Headers.Add("operation-id", "op-9");
        _responses.Enqueue(response);

        var result = await Interpreter.ExecuteAsync(
            new CodeExecutionRequest
            {
                SessionId = "session1",
                Code = "eA==",
                SanitizeInput = false,
                CodeInputType = CodeInputType.InlineBase64,
                CodeExecutionType = CodeExecutionType.Asynchronous,
                TimeoutInSeconds = 220,
                OutputStreamsMaxLength = 10,
                ReturnJupyterFormatExecutionResult = true,
                UseEmptyKernel = false,
                OperationId = "op-9"
            },
            CancellationToken.None);

        using var body = JsonDocument.Parse(_handler.Requests[0].Body!);
        Assert.Equal("InlineBase64", body.RootElement.GetProperty("codeInputType").GetString());
        Assert.Equal("Asynchronous", body.RootElement.GetProperty("executionType").GetString());
        Assert.Equal(10, body.RootElement.GetProperty("outputStreamsMaxLength").GetInt32());
        Assert.True(body.RootElement.GetProperty("returnJupyterFormatExecutionResult").GetBoolean());
        Assert.False(body.RootElement.GetProperty("useEmptyKernel").GetBoolean());
        Assert.Equal("op-9", _handler.Requests[0].Headers["operation-id"]);

        Assert.Equal("""{"a":[1]}""", result.Result!.ExecutionResult);
        Assert.Equal(12, result.Result.ExecutionTimeInMilliseconds);
        Assert.Equal("session1", result.Identifier);
        Assert.Equal("Asynchronous", result.ExecutionType);
        Assert.Equal("m", result.Error!.Message);
        Assert.Equal(new Uri(Base + "executions/e1"), result.OperationLocation);
        Assert.Equal("op-9", result.OperationId);
        Assert.Contains("\"executionTimeInMilliseconds\":12", result.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(221)]
    public async Task ExecuteAsync_WithTimeoutOutOfRange_ThrowsWithoutSending(int timeout)
    {
        var request = new CodeExecutionRequest { SessionId = "session1", Code = "x", TimeoutInSeconds = timeout };

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Interpreter.ExecuteAsync(request, CancellationToken.None));

        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task SendAsync_WithInvalidIdentifier_ThrowsWithoutSending()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Manager.GetSessionAsync("a&b=c", CancellationToken.None));

        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task SendAsync_WithValidationDisabled_EscapesIdentifier()
    {
        _options.ValidateIdentifiers = false;
        _responses.Enqueue(new HttpResponseMessage(HttpStatusCode.NoContent));

        await Manager.DeleteSessionAsync("a&b=c", CancellationToken.None);

        AssertRequest(HttpMethod.Delete, "session?identifier=a%26b%3Dc&api-version=2025-10-02-preview");
    }

    [Fact]
    public async Task SendAsync_RequestsConfiguredScopes()
    {
        _options.Scopes = ["custom-scope"];
        _responses.Enqueue(new HttpResponseMessage(HttpStatusCode.NoContent));

        await Manager.DeleteSessionAsync("session1", CancellationToken.None);

        _tokens.Verify(x => x.GetTokenAsync(new[] { "custom-scope" }, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WaitForExecutionAsync_PollsUntilTerminal()
    {
        Enqueue("""{"id":"e/1","status":"NotStarted"}""");
        Enqueue("""{"id":"e/1","status":"Running"}""");
        Enqueue("""{"id":"e/1","status":"canceled"}""");

        var result = await Interpreter.WaitForExecutionAsync("session1", "e/1", TimeSpan.FromMilliseconds(1), CancellationToken.None);

        Assert.Equal("canceled", result.Status);
        Assert.Equal(3, _handler.Requests.Count);
        AssertRequest(HttpMethod.Get, "executions/e%2F1?" + Common);
    }

    [Fact]
    public async Task UploadFileAsync_WithPath_PostsMultipartFile()
    {
        Enqueue(FileJson);

        var result = await Interpreter.UploadFileAsync(
            new FileUploadRequest { SessionId = "session1", FileName = "data.txt", FileContent = Encoding.UTF8.GetBytes("hello"), Path = "my dir" },
            CancellationToken.None);

        AssertRequest(HttpMethod.Post, "files?" + Common + "&path=my%20dir");
        Assert.Contains("name=file; filename=data.txt", _handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Equal(5_000_000_000, result.FileMetadata.SizeInBytes);
        Assert.Equal("/mnt/data/sub/a b.txt", result.FileMetadata.FullPath);
    }

    [Fact]
    public async Task FileOperations_UseExpectedMethodAndPath()
    {
        Enqueue(FileJson);
        _responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2]) });
        _responses.Enqueue(new HttpResponseMessage(HttpStatusCode.NoContent));
        var file = new FileDownloadRequest { SessionId = "session1", RemoteFileName = "a b.txt", Path = "sub" };

        var metadata = await Interpreter.GetFileMetadataAsync(file, CancellationToken.None);
        var download = await Interpreter.DownloadFileAsync(file, CancellationToken.None);
        await Interpreter.DeleteFileAsync(new FileDeleteRequest { SessionId = "session1", RemoteFileName = "a b.txt" }, CancellationToken.None);

        AssertRequest(HttpMethod.Get, "files/a%20b.txt?" + Common + "&path=sub", 0);
        AssertRequest(HttpMethod.Get, "files/a%20b.txt/content?" + Common + "&path=sub", 1);
        AssertRequest(HttpMethod.Delete, "files/a%20b.txt?" + Common, 2);
        Assert.Equal("a b.txt", metadata.Name);
        Assert.Equal([1, 2], download.FileContents);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    public async Task DeleteFileAsync_WithDotSegmentName_ThrowsWithoutSending(string name)
    {
        var request = new FileDeleteRequest { SessionId = "session1", RemoteFileName = name };

        await Assert.ThrowsAsync<ArgumentException>(() => Interpreter.DeleteFileAsync(request, CancellationToken.None));

        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task ListFilesAsync_FollowsNextLink()
    {
        var next = Base + "files?skip=1&identifier=session1&api-version=2025-10-02-preview";
        Enqueue($$"""{"value":[{{FileJson}}],"nextLink":"{{next}}"}""");
        Enqueue($$"""{"value":[{{FileJson}}]}""");

        var files = await Interpreter.ListFilesAsync(
            new FileListRequest { SessionId = "session1", Path = "sub", Recursive = true }, CancellationToken.None);

        Assert.Equal(2, files.Count);
        AssertRequest(HttpMethod.Get, "files?" + Common + "&path=sub&recursive=true", 0);
        Assert.Equal(next, _handler.Requests[1].Uri.AbsoluteUri);
    }

    [Theory]
    [InlineData("https://evil.example.com/files")]
    [InlineData("http://pool.example.com/files")]
    [InlineData("https://pool.example.com:8443/files")]
    [InlineData("//evil.example.com/files")]
    public async Task ListFilesAsync_WithForeignNextLink_DoesNotSendTheToken(string next)
    {
        Enqueue($$"""{"value":[],"nextLink":"{{next}}"}""");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Interpreter.ListFilesAsync("session1", CancellationToken.None));

        Assert.Single(_handler.Requests);
        _tokens.Verify(x => x.GetTokenAsync(It.IsAny<string[]>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListSessionsAsync_ReadsSessionsKeyAcrossPagesWithoutIdentifier()
    {
        Enqueue($$"""{"sessions":[{"identifier":"s001","etag":"v","expireAt":"2026-01-02T00:00:00Z"}],"nextLink":"{{Base}}listSessions?skip=1"}""");
        Enqueue("""{"sessions":[{"identifier":"s002","expiresAt":"2026-01-03T00:00:00Z"}],"nextLink":null}""");

        var sessions = new List<SessionInfo>();
        await foreach (var session in Manager.ListSessionsAsync())
        {
            sessions.Add(session);
        }

        AssertRequest(HttpMethod.Get, "listSessions?api-version=2025-10-02-preview", 0);
        AssertRequest(HttpMethod.Get, "listSessions?skip=1&api-version=2025-10-02-preview", 1);
        Assert.Equal(["s001", "s002"], sessions.Select(s => s.Identifier));
        Assert.Equal("v", sessions[0].ETag);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), sessions[0].ExpireAt);
        Assert.Equal(new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero), sessions[1].ExpireAt);
    }

    [Fact]
    public async Task GetSessionAsync_ReadsSessionInfo()
    {
        Enqueue("""{"identifier":"session1","createdAt":"2026-01-01T00:00:00Z","lastAccessedAt":"2026-01-01T01:00:00Z"}""");

        var session = await Manager.GetSessionAsync("session1", CancellationToken.None);

        AssertRequest(HttpMethod.Get, "session?" + Common);
        Assert.NotNull(session.CreatedAt);
        Assert.NotNull(session.LastAccessedAt);
        Assert.Null(session.ExpireAt);
    }

    [Fact]
    public async Task SendAsync_OnError_ThrowsSessionsExceptionWithoutQueryOrToken()
    {
        const string body = """{"error":{"code":"BodyCode","message":"bad thing","target":"code","details":[]}}""";
        var response = FakeHttpMessageHandler.Json(body, HttpStatusCode.BadRequest);
        response.Headers.Add("x-ms-error-code", "HeaderCode");
        response.Headers.Add("x-ms-request-id", "req-1");
        _responses.Enqueue(response);

        var ex = await Assert.ThrowsAsync<SessionsException>(() => Manager.GetSessionAsync("session1", CancellationToken.None));

        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Equal("HeaderCode", ex.ErrorCode);
        Assert.Equal("bad thing", ex.ErrorMessage);
        Assert.Equal("code", ex.Target);
        Assert.Equal("req-1", ex.RequestId);
        Assert.Equal(body, ex.ResponseBody);
        Assert.Contains("GET " + BasePath + "session", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("identifier", ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret-token", ex.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"error":{"code":"C","message":"M","details":"text"},"traceId":"T"}""", "C", "M", "T", null)]
    [InlineData("""{"error":{"code":"C","details":"text","traceId":"T"}}""", "C", "text", "T", null)]
    [InlineData("<html>oops", null, "<html>oops", null, null)]
    [InlineData("[1]", null, "[1]", null, null)]
    [InlineData("""{"error":"flat"}""", null, """{"error":"flat"}""", null, null)]
    [InlineData("", null, null, null, null)]
    [InlineData("""{"error":{"code":"\ud800"}}""", null, """{"error":{"code":"\ud800"}}""", null, null)]
    [InlineData("""{"error":{"code":"C","message":"M"}}""", "C", "M", null, "x-unknown-charset")]
    public async Task SendAsync_OnError_ParsesBothShapesAndMalformedBodies(string body, string? code, string? message, string? traceId, string? charSet)
    {
        var response = FakeHttpMessageHandler.Json(body, HttpStatusCode.Forbidden);
        if (charSet is not null)
        {
            response.Content.Headers.ContentType = MediaTypeHeaderValue.Parse($"application/json; charset={charSet}");
        }

        _responses.Enqueue(response);

        var ex = await Assert.ThrowsAsync<SessionsException>(() => Manager.GetSessionAsync("session1", CancellationToken.None));

        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);
        Assert.Equal(code, ex.ErrorCode);
        Assert.Equal(message, ex.ErrorMessage);
        Assert.Equal(traceId, ex.TraceId);
    }

    [Theory]
    [InlineData("https://evil.example.com/x")]
    [InlineData("//evil.example.com/x")]
    [InlineData("http://pool.example.com/x")]
    [InlineData("/x")]
    [InlineData("../x")]
    [InlineData("files/../../x")]
    [InlineData("files/%2e%2e/x")]
    [InlineData("files\\..\\x")]
    [InlineData(".. ")]
    [InlineData("x/.. ")]
    [InlineData(" ../x")]
    public async Task SendAsync_WithEscapingPath_ThrowsWithoutSendingTheToken(string path)
    {
        var client = Client;

        await Assert.ThrowsAsync<ArgumentException>(
            () => client.SendAsync(new SessionsRequest { Method = HttpMethod.Get, Path = path, SessionId = "session1" }, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => client.SendAsync(HttpMethod.Get, path, "session1", CancellationToken.None));

        Assert.Empty(_handler.Requests);
        _tokens.Verify(x => x.GetTokenAsync(It.IsAny<string[]>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("a\r\nX-Evil: 1")]
    [InlineData("a\nb")]
    [InlineData("a\u0000b")]
    public async Task ExecuteAsync_WithControlCharactersInOperationId_ThrowsWithoutSending(string operationId)
    {
        var request = new CodeExecutionRequest { SessionId = "session1", Code = "x", OperationId = operationId };

        await Assert.ThrowsAsync<ArgumentException>(() => Interpreter.ExecuteAsync(request, CancellationToken.None));

        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task SendAsync_WithControlCharactersInCustomHeader_ThrowsWithoutSending()
    {
        var request = new SessionsRequest { Method = HttpMethod.Get, Path = "session", SessionId = "session1" };
        request.Headers["x-custom"] = "ok\r\nX-Evil: 1";

        await Assert.ThrowsAsync<ArgumentException>(() => Client.SendAsync(request, CancellationToken.None));

        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task SendAsync_OnTransportError_PreservesRequestErrorAndStatusCode()
    {
        using var handler = new FakeHttpMessageHandler(
            _ => throw new HttpRequestException(HttpRequestError.NameResolutionError, "boom", null, HttpStatusCode.BadGateway));
        using var httpClient = new HttpClient(handler);
        var client = new SessionsHttpClient(httpClient, Microsoft.Extensions.Options.Options.Create(_options), _tokens.Object, new NoOpLogger<SessionsHttpClient>());

        var ex = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.SendAsync(HttpMethod.Get, "session", "session1", CancellationToken.None));

        Assert.Equal(HttpRequestError.NameResolutionError, ex.HttpRequestError);
        Assert.Equal(HttpStatusCode.BadGateway, ex.StatusCode);
    }

    [Fact]
    public async Task SendAsync_WhenLogging_DoesNotLogIdentifierOrQuery()
    {
        var logger = new CapturingLogger<SessionsHttpClient>();
        var client = new SessionsHttpClient(_httpClient, Microsoft.Extensions.Options.Options.Create(_options), _tokens.Object, logger);
        Enqueue("""{"identifier":"session1"}""");

        await new SessionManager(client).GetSessionAsync("session1", CancellationToken.None);

        Assert.NotEmpty(logger.Entries);
        Assert.All(logger.Entries, entry =>
        {
            Assert.DoesNotContain("session1", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("identifier", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("api-version", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-token", entry.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task ExecuteAsync_WhenLogging_LogsCodeOnlyAtTrace()
    {
        const string code = "secret_marker_value = 42";
        var logger = new CapturingLogger<CodeInterpreter>();
        Enqueue(ExecutionJson);

        await new CodeInterpreter(Client, logger).ExecuteAsync(new CodeExecutionRequest { SessionId = "session1", Code = code }, CancellationToken.None);

        Assert.Contains(logger.Entries, entry => entry.Level == Microsoft.Extensions.Logging.LogLevel.Trace && entry.Message.Contains(code, StringComparison.Ordinal));
        Assert.DoesNotContain(logger.Entries, entry => entry.Level >= Microsoft.Extensions.Logging.LogLevel.Debug && entry.Message.Contains(code, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task WaitForExecutionAsync_WithNonPositivePollInterval_ThrowsWithoutSending(int milliseconds)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => Interpreter.WaitForExecutionAsync("session1", "e1", TimeSpan.FromMilliseconds(milliseconds), CancellationToken.None));

        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task WaitForExecutionAsync_CanceledDuringDelay_ThrowsOperationCanceled()
    {
        Enqueue("""{"id":"e1","status":"Running"}""");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Interpreter.WaitForExecutionAsync("session1", "e1", TimeSpan.FromMinutes(5), cts.Token));

        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task ListFilesAsync_WithRepeatedNextLink_Throws()
    {
        var next = Base + "files?skip=1";
        Enqueue($$"""{"value":[],"nextLink":"{{next}}"}""");
        Enqueue($$"""{"value":[],"nextLink":"{{next}}"}""");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Interpreter.ListFilesAsync("session1", CancellationToken.None));

        Assert.Equal(2, _handler.Requests.Count);
    }

    [Fact]
    public async Task ListSessionsAsync_WithRepeatedNextLink_Throws()
    {
        var next = Base + "listSessions?skip=1";
        Enqueue($$"""{"sessions":[],"nextLink":"{{next}}"}""");
        Enqueue($$"""{"sessions":[],"nextLink":"{{next}}"}""");

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var unused in Manager.ListSessionsAsync())
            {
            }
        });

        Assert.Equal(2, _handler.Requests.Count);
    }

    [Fact]
    public async Task ListFilesAsync_WithEndlessPages_StopsAtPageLimit()
    {
        var page = 0;
        using var handler = new FakeHttpMessageHandler(
            _ => FakeHttpMessageHandler.Json($$"""{"value":[],"nextLink":"{{Base}}files?skip={{++page}}"}"""));
        using var httpClient = new HttpClient(handler);
        var client = new SessionsHttpClient(httpClient, Microsoft.Extensions.Options.Options.Create(_options), _tokens.Object, new NoOpLogger<SessionsHttpClient>());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new CodeInterpreter(client, new NoOpLogger<CodeInterpreter>()).ListFilesAsync("session1", CancellationToken.None));

        Assert.Equal(1000, handler.Requests.Count);
    }

    [Fact]
    public async Task ListSessionsAsync_WithEndlessPages_StopsAtPageLimit()
    {
        var page = 0;
        using var handler = new FakeHttpMessageHandler(
            _ => FakeHttpMessageHandler.Json($$"""{"sessions":[],"nextLink":"{{Base}}listSessions?skip={{++page}}"}"""));
        using var httpClient = new HttpClient(handler);
        var client = new SessionsHttpClient(httpClient, Microsoft.Extensions.Options.Options.Create(_options), _tokens.Object, new NoOpLogger<SessionsHttpClient>());

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var unused in new SessionManager(client).ListSessionsAsync())
            {
            }
        });

        Assert.Equal(1000, handler.Requests.Count);
    }

    [Fact]
    public async Task SendAsync_OnTransportError_DoesNotLeakQuery()
    {
        // An empty queue makes the handler throw; replace it with a transport failure.
        using var handler = new FakeHttpMessageHandler(_ => throw new HttpRequestException("boom"));
        using var httpClient = new HttpClient(handler);
        var client = new SessionsHttpClient(httpClient, Microsoft.Extensions.Options.Options.Create(_options), _tokens.Object, new NoOpLogger<SessionsHttpClient>());

        var ex = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.SendAsync(HttpMethod.Get, "session", "session1", CancellationToken.None));

        Assert.DoesNotContain("identifier", ex.Message, StringComparison.Ordinal);
    }

    private void Enqueue(string json) => _responses.Enqueue(FakeHttpMessageHandler.Json(json));

    private void AssertRequest(HttpMethod method, string relative, int? index = null)
    {
        var request = index is { } i ? _handler.Requests[i] : _handler.Requests[^1];
        Assert.Equal(method, request.Method);
        Assert.Equal(Base + relative, request.Uri.AbsoluteUri);
    }
}
