using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moedim.ACA.Sessions.Impl;
using Moedim.ACA.Sessions.Options;
using Moq;

namespace Moedim.ACA.Sessions.UnitTest.Impl;

public class EndpointGuardTests
{
    public static TheoryData<string> Rejected => new()
    {
        "http://example.com",
        "http://example.com/pool",
        "ftp://x",
        "http://localhost.evil.com",
        "http://127.0.0.1.evil.com"
    };

    public static TheoryData<string> Accepted => new()
    {
        "https://pool.example.com/",
        "HTTPS://EXAMPLE.COM",
        "http://localhost:5000",
        "http://127.0.0.1",
        "http://[::1]:8080"
    };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void ThrowIfInsecure_InsecureEndpoint_ThrowsWithParamName(string endpoint)
    {
        var exception = Assert.Throws<ArgumentException>(() => EndpointGuard.ThrowIfInsecure(new Uri(endpoint), nameof(endpoint)));

        Assert.Equal(nameof(endpoint), exception.ParamName);
        Assert.Contains("https is required", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public void ThrowIfInsecure_SecureOrLoopbackEndpoint_Passes(string endpoint)
        => EndpointGuard.ThrowIfInsecure(new Uri(endpoint), nameof(endpoint));

    [Fact]
    public void ThrowIfInsecure_RelativeUri_PassesThrough()
        => EndpointGuard.ThrowIfInsecure(new Uri("/relative", UriKind.Relative), "endpoint");

    [Fact]
    public void ThrowIfInsecure_Null_Throws()
        => Assert.Throws<ArgumentNullException>(() => EndpointGuard.ThrowIfInsecure(null!, "endpoint"));

    [Theory]
    [MemberData(nameof(Rejected))]
    public void SessionsHttpClientOptions_InsecureEndpoint_Throws(string endpoint)
    {
        var options = new SessionsHttpClientOptions();

        Assert.Throws<ArgumentException>(() => options.Endpoint = new Uri(endpoint));
        Assert.Null(options.Endpoint);
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public void SessionsHttpClientOptions_AcceptedEndpoint_IsStoredWithTrailingSlash(string endpoint)
    {
        var options = new SessionsHttpClientOptions { Endpoint = new Uri(endpoint) };

        Assert.NotNull(options.Endpoint);
        Assert.EndsWith("/", options.Endpoint.AbsoluteUri, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Rejected))]
    public void CustomContainerSessionOptions_InsecureEndpoint_Throws(string endpoint)
    {
        var options = new CustomContainerSessionOptions();

        Assert.Throws<ArgumentException>(() => options.Endpoint = new Uri(endpoint));
        Assert.Null(options.Endpoint);
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public void CustomContainerSessionOptions_AcceptedEndpoint_IsStored(string endpoint)
    {
        var options = new CustomContainerSessionOptions { Endpoint = new Uri(endpoint) };

        Assert.NotNull(options.Endpoint);
        Assert.EndsWith("/", options.Endpoint.AbsoluteUri, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Rejected))]
    public void CustomContainerSessionClient_InsecureEndpoint_ThrowsFromConstructor(string endpoint)
    {
        // The setter guard blocks insecure values, so write the backing field to exercise the constructor's own guard.
        var holder = new CustomContainerSessionOptions();
        var field = typeof(CustomContainerSessionOptions).GetField("<Endpoint>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(field);
        field.SetValue(holder, new Uri(endpoint));
        var options = Microsoft.Extensions.Options.Options.Create(holder);

        using var http = new HttpClient();
        var exception = Assert.Throws<ArgumentException>(
            () => new CustomContainerSessionClient(http, options, new Mock<IAzureTokenProvider>().Object));

        Assert.Equal("options", exception.ParamName);
        Assert.Contains("https is required", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public void CustomContainerSessionClient_AcceptedEndpoint_Constructs(string endpoint)
    {
        var options = Microsoft.Extensions.Options.Options.Create(new CustomContainerSessionOptions { Endpoint = new Uri(endpoint) });
        using var http = new HttpClient();

        var client = new CustomContainerSessionClient(http, options, new Mock<IAzureTokenProvider>().Object);

        Assert.NotNull(client);
    }

    [Fact]
    public void CustomContainerSessionClient_RelativeEndpoint_KeepsExistingMessage()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new CustomContainerSessionOptions { Endpoint = new Uri("/pool", UriKind.Relative) });
        using var http = new HttpClient();

        var exception = Assert.Throws<ArgumentException>(
            () => new CustomContainerSessionClient(http, options, new Mock<IAzureTokenProvider>().Object));

        Assert.Equal("An absolute Endpoint must be provided. (Parameter 'options')", exception.Message);
    }

    [Fact]
    public void CustomContainerSessionClient_MissingEndpoint_KeepsExistingMessage()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new CustomContainerSessionOptions());
        using var http = new HttpClient();

        var exception = Assert.Throws<ArgumentException>(
            () => new CustomContainerSessionClient(http, options, new Mock<IAzureTokenProvider>().Object));

        Assert.Equal("An absolute Endpoint must be provided. (Parameter 'options')", exception.Message);
    }

    [Fact]
    public void AddSessionsHttpClient_ConfiguredHttpEndpoint_ThrowsWhenOptionsResolved()
    {
        var services = new ServiceCollection();
        var values = new Dictionary<string, string?> { ["ACASessions:SessionsHttpClient:Endpoint"] = "http://pool.example.com/" };
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddSessionsHttpClient();
        using var provider = services.BuildServiceProvider();

        Assert.Throws<ArgumentException>(() => provider.GetRequiredService<IOptions<SessionsHttpClientOptions>>().Value);
    }

    [Fact]
    public void AddSessionsHttpClient_ConfiguredLoopbackHttpEndpoint_Resolves()
    {
        var services = new ServiceCollection();
        var values = new Dictionary<string, string?> { ["ACASessions:SessionsHttpClient:Endpoint"] = "http://localhost:5000" };
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddSessionsHttpClient();
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<SessionsHttpClientOptions>>().Value;

        Assert.Equal("http://localhost:5000/", options.Endpoint!.AbsoluteUri);
    }
}
