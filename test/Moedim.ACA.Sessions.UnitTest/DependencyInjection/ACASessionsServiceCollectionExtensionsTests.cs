using System.Net;
using Azure.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Moedim.ACA.Sessions.Impl;
using Moedim.ACA.Sessions.Options;

namespace Moedim.ACA.Sessions.UnitTest.DependencyInjection;

public class ACASessionsServiceCollectionExtensionsTests
{
    [Fact]
    public void AddACASessions_WhenCalled_RegistersHttpClientFactory()
    {
        var services = new ServiceCollection();

        // Provide an IConfiguration so the extension's Configure<IConfiguration> can be resolved.
        var config = new ConfigurationBuilder().AddInMemoryCollection([]).Build();
        services.AddSingleton<IConfiguration>(config);

        services.AddACASessions();

        using var provider = services.BuildServiceProvider();

        var factory = provider.GetService<IHttpClientFactory>();

        Assert.NotNull(factory);
    }

    [Fact]
    public void AddACASessions_WithConfiguration_ConfiguresAzureTokenProviderOptions()
    {
        var services = new ServiceCollection();

        var values = new Dictionary<string, string?>
        {
            ["ACASessions:AzureTokenProvider:RefreshBeforeMinutes"] = "15"
        };

        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        services.AddSingleton<IConfiguration>(config);

        services.AddACASessions();

        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<AzureTokenProviderOptions>>().Value;

        Assert.Equal(15, options.RefreshBeforeMinutes);
    }

    [Fact]
    public void AddACASessions_WithMissingConfiguration_UsesDefaults()
    {
        var services = new ServiceCollection();

        var config = new ConfigurationBuilder().AddInMemoryCollection([]).Build();
        services.AddSingleton<IConfiguration>(config);

        services.AddACASessions();

        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<AzureTokenProviderOptions>>().Value;

        Assert.Equal(5, options.RefreshBeforeMinutes);
    }

    [Fact]
    public void AddACASessions_WithConfiguration_BindsAllOptions()
    {
        var values = new Dictionary<string, string?>
        {
            ["ACASessions:AzureTokenProvider:ManagedIdentityClientId"] = "client-1",
            ["ACASessions:SessionsHttpClient:Endpoint"] = "https://pool.example.com/pool",
            ["ACASessions:SessionsHttpClient:ApiVersion"] = "v9",
            ["ACASessions:SessionsHttpClient:Scopes:0"] = "scope-a",
            ["ACASessions:SessionsHttpClient:Scopes:1"] = "scope-b",
            ["ACASessions:SessionsHttpClient:ValidateIdentifiers"] = "false"
        };
        using var provider = Build(values, services => services.AddACASessions());

        var http = provider.GetRequiredService<IOptions<SessionsHttpClientOptions>>().Value;
        var token = provider.GetRequiredService<IOptions<AzureTokenProviderOptions>>().Value;

        Assert.Equal("client-1", token.ManagedIdentityClientId);
        Assert.Equal(new Uri("https://pool.example.com/pool/"), http.Endpoint);
        Assert.Equal("v9", http.ApiVersion);
        Assert.Equal(["scope-a", "scope-b"], http.Scopes);
        Assert.False(http.ValidateIdentifiers);
    }

    [Fact]
    public void AddACASessions_WhenCalled_RegistersSessionManagerAndCodeInterpreter()
    {
        using var provider = Build(Endpoint(), services => services.AddACASessions());
        using var scope = provider.CreateScope();

        Assert.IsType<SessionManager>(scope.ServiceProvider.GetRequiredService<ISessionManager>());
        Assert.IsType<CodeInterpreter>(scope.ServiceProvider.GetRequiredService<ICodeInterpreter>());
    }

    [Fact]
    public async Task AddACASessions_WithCredential_UsesItForTokens()
    {
        var credential = new TestTokenCredential([new AccessToken("from-di", DateTimeOffset.UtcNow.AddHours(1))]);
        using var provider = Build(Endpoint(), services => services.AddACASessions(credential));

        var token = await provider.GetRequiredService<IAzureTokenProvider>()
            .GetTokenAsync(["scope"], CancellationToken.None);

        Assert.Same(credential, provider.GetRequiredService<TokenCredential>());
        Assert.Equal("from-di", token.Token);
    }

    [Theory]
    [InlineData("GET", 4)]
    [InlineData("POST", 1)]
    [InlineData("DELETE", 1)]
    public async Task AddACASessions_OnTransientFailure_RetriesOnlySafeMethods(string method, int expectedAttempts)
    {
        using var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        using var provider = Build(Endpoint(), services =>
        {
            services.AddACASessions(new TestTokenCredential([]));

            // Registering twice must not stack a second retry pipeline.
            services.AddACASessions();
            services.ConfigureAll<HttpStandardResilienceOptions>(o => o.Retry.Delay = TimeSpan.Zero);
            services.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => handler));
        });
        var client = provider.GetRequiredService<ISessionsHttpClient>();

        await Assert.ThrowsAsync<SessionsException>(
            () => client.SendAsync(new HttpMethod(method), "executions", "session1", CancellationToken.None));

        Assert.Equal(expectedAttempts, handler.Requests.Count);
    }

    [Fact]
    public void AddACASessions_WhenCalled_ConfiguresResilienceTimeoutsAndInfiniteHttpClientTimeout()
    {
        using var provider = Build(Endpoint(), services => services.AddACASessions());

        var resilience = provider.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>()
            .Get(nameof(ISessionsHttpClient) + "-standard");
        var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(ISessionsHttpClient));

        Assert.Equal(TimeSpan.FromSeconds(240), resilience.AttemptTimeout.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(300), resilience.TotalRequestTimeout.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(480), resilience.CircuitBreaker.SamplingDuration);
        Assert.Equal(Timeout.InfiniteTimeSpan, httpClient.Timeout);
    }

    private static Dictionary<string, string?> Endpoint()
        => new() { ["ACASessions:SessionsHttpClient:Endpoint"] = "https://pool.example.com/" };

    private static ServiceProvider Build(Dictionary<string, string?> values, Action<IServiceCollection> configure)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        configure(services);
        return services.BuildServiceProvider();
    }
}
