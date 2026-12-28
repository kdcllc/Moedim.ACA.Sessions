using System.Net;
using Azure.Core;
using Moedim.ACA.Sessions.Impl;
using Moedim.ACA.Sessions.Models;
using Moedim.ACA.Sessions.Options;
using Moq;

namespace Moedim.ACA.Sessions.UnitTest.Impl;

public sealed class CustomContainerSessionClientTests : IDisposable
{
    private const string Endpoint = "https://pool.env.region.azurecontainerapps.io/base";
    private const string Version = "api-version=2025-02-02-preview";
    private const string SessionJson = """{"identifier":"session1","etag":"t","expiresAt":"2026-01-02T03:04:05Z"}""";

    private readonly Mock<IAzureTokenProvider> _tokens = new();
    private readonly CustomContainerSessionOptions _options = new() { Endpoint = new Uri(Endpoint) };
    private readonly Queue<HttpResponseMessage> _responses = new();
    private readonly FakeHttpMessageHandler _handler;
    private readonly HttpClient _httpClient;

    public CustomContainerSessionClientTests()
    {
        _tokens.Setup(x => x.GetTokenAsync(It.IsAny<string[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccessToken("secret-token", DateTimeOffset.UtcNow.AddHours(1)));
        _handler = new FakeHttpMessageHandler(_ => _responses.Count > 0 ? _responses.Dequeue() : new HttpResponseMessage(HttpStatusCode.OK));
        _httpClient = new HttpClient(_handler);
    }

    private CustomContainerSessionClient Client => new(
        _httpClient,
        Microsoft.Extensions.Options.Options.Create(_options),
        _tokens.Object);

    public void Dispose()
    {
        _httpClient.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task GetSessionAsync_PostsWithIdentifierAndApiVersion()
    {
        _responses.Enqueue(FakeHttpMessageHandler.Json(SessionJson));

        var session = await Client.GetSessionAsync("session1", CancellationToken.None);

        AssertSingle(HttpMethod.Post, "/base/.management/getSession?identifier=session1&" + Version);
        Assert.Null(_handler.Requests[0].Body);
        Assert.Equal("session1", session.Identifier);
        Assert.NotNull(session.ExpireAt);
    }

    [Fact]
    public async Task StopSessionAsync_PostsAndAcceptsTextBody()
    {
        _responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("stopped") });

        await Client.StopSessionAsync("session1", CancellationToken.None);

        AssertSingle(HttpMethod.Post, "/base/.management/stopSession?identifier=session1&" + Version);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LifecycleCalls_NonSuccess_ThrowWithoutQueryOrToken(bool stop)
    {
        _responses.Enqueue(FakeHttpMessageHandler.Json("""{"error":{"code":"Nope"}}""", HttpStatusCode.NotFound));

        var error = await Assert.ThrowsAsync<SessionsException>(() => stop
            ? Client.StopSessionAsync("session1", CancellationToken.None)
            : Client.GetSessionAsync("session1", CancellationToken.None));

        Assert.Equal("Nope", error.ErrorCode);
        Assert.DoesNotContain("session1", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-token", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSessionsAsync_ReadsValueAndFollowsNextLink()
    {
        _responses.Enqueue(FakeHttpMessageHandler.Json($$"""{"value":[{{SessionJson}}],"count":1,"nextLink":"{{Endpoint}}/.management/listSessions?skip=1"}"""));
        _responses.Enqueue(FakeHttpMessageHandler.Json($$"""{"value":[{{SessionJson}}],"nextLink":"/base/.management/listSessions?skip=2&{{Version}}"}"""));
        _responses.Enqueue(FakeHttpMessageHandler.Json("""{"value":[],"nextLink":""}"""));

        Assert.Equal(2, (await ListAsync()).Count);

        Assert.All(_handler.Requests, r => Assert.Equal(HttpMethod.Post, r.Method));
        Assert.Equal(
            [
                "/base/.management/listSessions?" + Version,
                "/base/.management/listSessions?skip=1&" + Version,
                "/base/.management/listSessions?skip=2&" + Version
            ],
            _handler.Requests.Select(r => r.Uri.PathAndQuery));
    }

    [Theory]
    [InlineData("https://evil.example.com/x")]
    [InlineData("//evil.example.com/x")]
    [InlineData("http://pool.env.region.azurecontainerapps.io/x")]
    [InlineData("https://pool.env.region.azurecontainerapps.io:444/x")]
    public async Task ListSessionsAsync_ForeignNextLink_IsRefused(string link)
    {
        _responses.Enqueue(FakeHttpMessageHandler.Json($$"""{"value":[],"nextLink":"{{link}}"}"""));

        await Assert.ThrowsAsync<InvalidOperationException>(ListAsync);

        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task ListSessionsAsync_RepeatedNextLink_StopsWithPageGuard()
    {
        for (var i = 0; i < 3; i++)
        {
            _responses.Enqueue(FakeHttpMessageHandler.Json("""{"value":[],"nextLink":".management/listSessions?skip=1"}"""));
        }

        await Assert.ThrowsAsync<InvalidOperationException>(ListAsync);

        Assert.Equal(2, _handler.Requests.Count);
    }

    [Theory]
    [InlineData("api/run?x=1&y=a%20b", "/base/api/run?x=1&y=a%20b&identifier=session1")]
    [InlineData("api/run", "/base/api/run?identifier=session1")]
    [InlineData("", "/base/?identifier=session1")]
    [InlineData("a..b/c?path=../x", "/base/a..b/c?path=../x&identifier=session1")]
    public async Task SendAsync_AppendsIdentifierAndToken(string path, string expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, new Uri(path, UriKind.Relative)) { Content = new StringContent("body") };

        using var response = await Client.SendAsync("session1", request, CancellationToken.None);

        AssertSingle(HttpMethod.Put, expected);
        Assert.Equal("body", _handler.Requests[0].Body);
    }

    [Fact]
    public async Task SendAsync_ReplacesAuthorizationAndClearsHost()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api");
        request.Headers.Add("Authorization", "Bearer caller");
        request.Headers.Host = "evil.example.com";

        using var response = await Client.SendAsync("session1", request, CancellationToken.None);

        AssertSingle(HttpMethod.Get, "/base/api?identifier=session1");
        Assert.False(_handler.Requests[0].Headers.ContainsKey("Host"));
    }

    [Theory]
    [InlineData("https://evil.example.com/x")]
    [InlineData("https://pool.env.region.azurecontainerapps.io/base/x")]
    [InlineData("//evil.example.com/x")]
    [InlineData(" //evil.example.com/x")]
    [InlineData("/\t/evil.example.com/x")]
    [InlineData("\\\\evil.example.com\\x")]
    [InlineData("/api/run")]
    [InlineData("../x")]
    [InlineData("api/../../x")]
    [InlineData("api/%2e%2e/x")]
    [InlineData("api%2F..%2Fx")]
    [InlineData("api/..")]
    [InlineData(".. ")]
    [InlineData("x/.. ")]
    [InlineData("api?identifier=other")]
    [InlineData("api?a=1&Identif%69er=other")]
    public async Task SendAsync_UnsafeUri_ThrowsWithoutTokenOrRequest(string uri)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(uri, UriKind.RelativeOrAbsolute));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Client.SendAsync("session1", request, CancellationToken.None));

        Assert.DoesNotContain("other", error.Message.Replace("other than", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Null(request.Headers.Authorization);
        Assert.Empty(_handler.Requests);
        _tokens.Verify(x => x.GetTokenAsync(It.IsAny<string[]>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendAsync_NonSuccess_PassesThrough()
    {
        _responses.Enqueue(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("boom") });
        using var request = new HttpRequestMessage(HttpMethod.Get, "api");

        using var response = await Client.SendAsync("session1", request, CancellationToken.None);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("boom", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SendAsync_Redirect_IsReturnedUnchanged()
    {
        var redirect = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
        redirect.Headers.Location = new Uri("https://evil.example.com/x");
        _responses.Enqueue(redirect);
        using var request = new HttpRequestMessage(HttpMethod.Post, "api") { Content = new StringContent("body") };

        using var response = await Client.SendAsync("session1", request, CancellationToken.None);

        Assert.Same(redirect, response);
        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal(new Uri("https://evil.example.com/x"), response.Headers.Location);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task SendAsync_ReturnsBeforeTheBodyIsRead()
    {
        _responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnreadableContent() });
        using var request = new HttpRequestMessage(HttpMethod.Get, "api");

        using var response = await Client.SendAsync("session1", request, CancellationToken.None);

        Assert.IsType<UnreadableContent>(response.Content);
    }

    [Fact]
    public async Task SendAsync_RequestsTheConfiguredScopes()
    {
        _options.Scopes = ["custom-scope/.default"];
        using var request = new HttpRequestMessage(HttpMethod.Get, "api");

        using var response = await Client.SendAsync("session1", request, CancellationToken.None);

        _tokens.Verify(
            x => x.GetTokenAsync(
                It.Is<string[]>(s => s.SequenceEqual(new[] { "custom-scope/.default" })),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SendAsync_TransportError_MessageOmitsQueryAndToken()
    {
        using var handler = new FakeHttpMessageHandler(_ => throw new HttpRequestException("connection refused"));
        using var httpClient = new HttpClient(handler);
        var client = new CustomContainerSessionClient(httpClient, Microsoft.Extensions.Options.Options.Create(_options), _tokens.Object);
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/run?code=query-secret");

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync("session1", request, CancellationToken.None));

        Assert.Contains("/base/api/run", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("identifier=", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("query-secret", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret-token", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("bad id")]
    [InlineData("a&identifier=b")]
    public async Task AllOperations_InvalidIdentifier_Throw(string id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api");

        await Assert.ThrowsAsync<ArgumentException>(() => Client.SendAsync(id, request, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => Client.GetSessionAsync(id, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => Client.StopSessionAsync(id, CancellationToken.None));
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task SendAsync_ValidationDisabled_EscapesIdentifier()
    {
        _options.ValidateIdentifiers = false;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api");

        using var response = await Client.SendAsync("a&b c", request, CancellationToken.None);

        AssertSingle(HttpMethod.Get, "/base/api?identifier=a%26b%20c");
    }

    [Fact]
    public void Constructor_WithoutEndpoint_Throws()
    {
        _options.Endpoint = null;

        Assert.Throws<ArgumentException>(() => Client);
    }

    private async Task<List<SessionInfo>> ListAsync()
    {
        var sessions = new List<SessionInfo>();
        await foreach (var session in Client.ListSessionsAsync())
        {
            sessions.Add(session);
        }

        return sessions;
    }

    private void AssertSingle(HttpMethod method, string pathAndQuery)
    {
        var sent = Assert.Single(_handler.Requests);
        Assert.Equal(method, sent.Method);
        Assert.Equal("pool.env.region.azurecontainerapps.io", sent.Uri.Host);
        Assert.Equal(pathAndQuery, sent.Uri.PathAndQuery);
        Assert.Equal("Bearer secret-token", sent.Headers["Authorization"]);
    }

    // Fails any attempt to buffer the body, as HttpCompletionOption.ResponseContentRead would.
    private sealed class UnreadableContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => throw new IOException("The body must not be read.");

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
