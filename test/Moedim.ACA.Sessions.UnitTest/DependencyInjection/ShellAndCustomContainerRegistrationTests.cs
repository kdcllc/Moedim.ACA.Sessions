using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moedim.ACA.Sessions.Impl;
using Moedim.ACA.Sessions.Options;

namespace Moedim.ACA.Sessions.UnitTest.DependencyInjection;

public class ShellAndCustomContainerRegistrationTests
{
    [Fact]
    public void AddACASessions_RegistersShellButNotCustomContainer()
    {
        var values = new Dictionary<string, string?> { ["ACASessions:SessionsHttpClient:Endpoint"] = "https://pool.example.com/p" };
        using var provider = Build(values, s => s.AddACASessions());
        using var scope = provider.CreateScope();

        Assert.IsType<ShellInterpreter>(scope.ServiceProvider.GetRequiredService<IShellInterpreter>() as object);
        Assert.Null(provider.GetService<ICustomContainerSessionClient>());
    }

    [Fact]
    public void AddACASessionsCustomContainer_BindsOptionsAndResolvesClient()
    {
        var values = new Dictionary<string, string?>
        {
            ["ACASessions:CustomContainer:Endpoint"] = "https://pool.example.com/x",
            ["ACASessions:CustomContainer:ManagementApiVersion"] = "v9",
            ["ACASessions:CustomContainer:Scopes:0"] = "scope-a",
            ["ACASessions:CustomContainer:ValidateIdentifiers"] = "false"
        };

        using var provider = Build(values, s => s.AddACASessionsCustomContainer().AddACASessionsCustomContainer());

        var options = provider.GetRequiredService<IOptions<CustomContainerSessionOptions>>().Value;
        Assert.Equal(new Uri("https://pool.example.com/x/"), options.Endpoint);
        Assert.Equal("v9", options.ManagementApiVersion);
        Assert.Equal(["scope-a"], options.Scopes);
        Assert.False(options.ValidateIdentifiers);
        Assert.IsType<CustomContainerSessionClient>(provider.GetRequiredService<ICustomContainerSessionClient>() as object);
        Assert.NotNull(provider.GetRequiredService<IAzureTokenProvider>());
    }

    [Fact]
    public void CustomContainerOptions_Defaults()
    {
        var options = new CustomContainerSessionOptions();

        Assert.Null(options.Endpoint);
        Assert.Equal("2025-02-02-preview", options.ManagementApiVersion);
        Assert.Equal(["https://dynamicsessions.io/.default"], options.Scopes);
        Assert.True(options.ValidateIdentifiers);
    }

    [Theory]
    [InlineData(nameof(ICustomContainerSessionClient))]
    [InlineData(nameof(ISessionsHttpClient))]
    public void TypedClients_DoNotFollowRedirects(string clientName)
    {
        using var provider = Build([], s => s.AddACASessions().AddACASessionsCustomContainer());

        var handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(clientName);
        while (handler is DelegatingHandler { InnerHandler: { } inner })
        {
            handler = inner;
        }

        Assert.False(handler switch
        {
            SocketsHttpHandler sockets => sockets.AllowAutoRedirect,
            HttpClientHandler client => client.AllowAutoRedirect,
            _ => throw new InvalidOperationException($"Unexpected primary handler {handler.GetType()}.")
        });
    }

    private static ServiceProvider Build(Dictionary<string, string?> values, Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddLogging();
        register(services);
        return services.BuildServiceProvider(validateScopes: true);
    }
}
