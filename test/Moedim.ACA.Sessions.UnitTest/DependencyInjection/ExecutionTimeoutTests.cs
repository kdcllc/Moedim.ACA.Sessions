using System.Diagnostics;
using Azure.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Moedim.ACA.Sessions.Impl;
using Moedim.ACA.Sessions.Models;
using Moedim.ACA.Sessions.Options;
using Polly;
using Polly.Timeout;

namespace Moedim.ACA.Sessions.UnitTest.DependencyInjection;

public sealed class ExecutionTimeoutTests
{
    private const string ClientName = nameof(ISessionsHttpClient);

    [Fact]
    public async Task AddSessionsHttpClient_StampedShellRequest_UsesPerRequestTimeouts()
    {
        var seen = new List<(TimeSpan Attempt, TimeSpan Total)>();
        HttpStandardResilienceOptions? resilience = null;
        using var handler = new RecordingHandler(async (request, _) =>
        {
            seen.Add(await ResolveAsync(request, resilience!));
            return Ok();
        });
        using var provider = Build(handler);
        resilience = Resilience(provider);

        await Shell(provider, 600);

        var (attempt, total) = Assert.Single(seen);
        Assert.Equal(TimeSpan.FromSeconds(630), attempt);
        Assert.True(total >= TimeSpan.FromSeconds(690), $"total was {total}");
        Assert.Equal(TimeSpan.FromSeconds(690), total);
    }

    [Fact]
    public async Task AddSessionsHttpClient_CodeRequest_UsesTimeoutPlusMargin()
    {
        var seen = new List<(TimeSpan Attempt, TimeSpan Total)>();
        HttpStandardResilienceOptions? resilience = null;
        using var handler = new RecordingHandler(async (request, _) =>
        {
            seen.Add(await ResolveAsync(request, resilience!));
            return Ok();
        });
        using var provider = Build(handler);
        resilience = Resilience(provider);
        var client = provider.GetRequiredService<ISessionsHttpClient>();

        using var response = await client.SendAsync(StampedRequest(220), CancellationToken.None);

        var (attempt, total) = Assert.Single(seen);
        Assert.Equal(TimeSpan.FromSeconds(250), attempt);
        Assert.Equal(TimeSpan.FromSeconds(310), total);
    }

    [Fact]
    public async Task AddSessionsHttpClient_UnstampedRequest_UsesDefaultTimeouts()
    {
        var seen = new List<(TimeSpan Attempt, TimeSpan Total)>();
        HttpStandardResilienceOptions? resilience = null;
        using var handler = new RecordingHandler(async (request, _) =>
        {
            seen.Add(await ResolveAsync(request, resilience!));
            return Ok();
        });
        using var provider = Build(handler);
        resilience = Resilience(provider);
        var client = provider.GetRequiredService<ISessionsHttpClient>();

        using var response = await client.SendAsync(new SessionsRequest { Method = HttpMethod.Get, Path = "executions", SessionId = "session1" }, CancellationToken.None);

        var (attempt, total) = Assert.Single(seen);
        Assert.Equal(TimeSpan.FromSeconds(240), attempt);
        Assert.Equal(TimeSpan.FromSeconds(300), total);
    }

    [Fact]
    public async Task SendAsync_TimeoutAboveCap_ThrowsWithoutSending()
    {
        using var handler = new RecordingHandler((_, _) => Task.FromResult(Ok()));
        using var provider = Build(handler);
        var client = provider.GetRequiredService<ISessionsHttpClient>();

        var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => client.SendAsync(StampedRequest(3601), CancellationToken.None));

        Assert.Equal("request", exception.ParamName);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task SendAsync_TimeoutAtCap_IsSent()
    {
        using var handler = new RecordingHandler((_, _) => Task.FromResult(Ok()));
        using var provider = Build(handler);
        var client = provider.GetRequiredService<ISessionsHttpClient>();

        using var response = await client.SendAsync(StampedRequest(3600), CancellationToken.None);

        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task SendAsync_InternalHeader_NeverReachesPrimaryHandler()
    {
        IEnumerable<string>? names = null;
        using var handler = new RecordingHandler((request, _) =>
        {
            names = request.Headers.Select(h => h.Key).ToList();
            return Task.FromResult(Ok());
        });
        using var provider = Build(handler);
        var client = provider.GetRequiredService<ISessionsHttpClient>();
        var request = StampedRequest(100);
        request.Headers["operation-id"] = "op-1";

        using var response = await client.SendAsync(request, CancellationToken.None);

        Assert.NotNull(names);
        Assert.DoesNotContain(names, n => string.Equals(n, ExecutionTimeouts.HeaderName, StringComparison.OrdinalIgnoreCase));
        Assert.Contains("operation-id", names);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("")]
    public async Task SendAsync_MalformedTimeoutHeader_ThrowsArgumentExceptionWithoutSending(string value)
    {
        using var handler = new RecordingHandler((_, _) => Task.FromResult(Ok()));
        using var provider = Build(handler);
        var client = provider.GetRequiredService<ISessionsHttpClient>();
        var request = new SessionsRequest { Method = HttpMethod.Post, Path = "executions", SessionId = "session1" };
        request.Headers[ExecutionTimeouts.HeaderName] = value;

        await Assert.ThrowsAsync<ArgumentException>(() => client.SendAsync(request, CancellationToken.None));

        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task SendAsync_StampedShellRequestCancelled_ThrowsPromptly()
    {
        using var handler = new RecordingHandler(async (_, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return Ok();
        });
        using var provider = Build(handler);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var watch = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Shell(provider, 600, cts.Token));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"cancellation took {watch.Elapsed}");
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public void MaxExecutionTimeout_Default_IsSixtyMinutes()
        => Assert.Equal(TimeSpan.FromMinutes(60), new SessionsHttpClientOptions().MaxExecutionTimeout);

    [Fact]
    public void MaxExecutionTimeout_ConfigKey_Binds()
    {
        using var provider = BuildOptionsOnly(new Dictionary<string, string?>
        {
            ["ACASessions:SessionsHttpClient:MaxExecutionTimeout"] = "00:10:00"
        });

        Assert.Equal(TimeSpan.FromMinutes(10), provider.GetRequiredService<IOptions<SessionsHttpClientOptions>>().Value.MaxExecutionTimeout);
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:01:00")]
    public void MaxExecutionTimeout_ConfigNonPositive_ThrowsWhenResolved(string value)
    {
        using var provider = BuildOptionsOnly(new Dictionary<string, string?>
        {
            ["ACASessions:SessionsHttpClient:MaxExecutionTimeout"] = value
        });

        Assert.Throws<ArgumentOutOfRangeException>(() => provider.GetRequiredService<IOptions<SessionsHttpClientOptions>>().Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MaxExecutionTimeout_SetterNonPositive_Throws(int seconds)
    {
        var options = new SessionsHttpClientOptions();

        Assert.Throws<ArgumentOutOfRangeException>(() => options.MaxExecutionTimeout = TimeSpan.FromSeconds(seconds));
        Assert.Equal(TimeSpan.FromMinutes(60), options.MaxExecutionTimeout);
    }

    private static HttpResponseMessage Ok() => FakeHttpMessageHandler.Json("""{"id":"e1","status":"Succeeded"}""");

    private static SessionsRequest StampedRequest(int seconds)
    {
        var request = new SessionsRequest { Method = HttpMethod.Post, Path = "executions", SessionId = "session1" };
        request.Headers[ExecutionTimeouts.HeaderName] = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return request;
    }

    private static async Task Shell(ServiceProvider provider, int timeoutSeconds, CancellationToken token = default)
    {
        var interpreter = new ShellInterpreter(provider.GetRequiredService<ISessionsHttpClient>());
        await interpreter.ExecuteAsync(
            new ShellExecutionRequest { SessionId = "session1", ShellCommand = "ls", TimeoutInSeconds = timeoutSeconds },
            token);
    }

    // Resolves the timeouts the registered pipeline's generators produce for the context the request carries.
    private static async Task<(TimeSpan Attempt, TimeSpan Total)> ResolveAsync(HttpRequestMessage request, HttpStandardResilienceOptions options)
    {
        var context = request.GetResilienceContext();
        Assert.NotNull(context);
        return (
            await options.AttemptTimeout.TimeoutGenerator!(new TimeoutGeneratorArguments(context)),
            await options.TotalRequestTimeout.TimeoutGenerator!(new TimeoutGeneratorArguments(context)));
    }

    private static ServiceProvider Build(HttpMessageHandler handler)
    {
        var services = new ServiceCollection();
        var values = new Dictionary<string, string?> { ["ACASessions:SessionsHttpClient:Endpoint"] = "https://pool.example.com/" };
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddACASessions(new TestTokenCredential([new AccessToken("t", DateTimeOffset.UtcNow.AddHours(1))]));
        services.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => handler));
        var provider = services.BuildServiceProvider();
        return provider;
    }

    private static HttpStandardResilienceOptions Resilience(ServiceProvider provider)
        => provider.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>().Get(ClientName + "-standard");

    private static ServiceProvider BuildOptionsOnly(Dictionary<string, string?> values)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddSessionsHttpClient();
        return services.BuildServiceProvider();
    }

    private sealed class RecordingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return respond(request, cancellationToken);
        }
    }
}
