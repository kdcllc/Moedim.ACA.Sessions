using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using OpenAI.Chat;

namespace Moedim.ACA.Sessions.Example;

/// <summary>
/// Agent that executes code through the session pool's platform-managed MCP server (preview),
/// instead of the library's Code Interpreter plugin.
/// </summary>
/// <remarks>
/// Configure <c>AcaMcp:Endpoint</c> (the pool's <c>mcpServerEndpoint</c>) and <c>AcaMcp:ApiKey</c>.
/// The API key is a secret: keep it in user secrets or the <c>AcaMcp__ApiKey</c> environment variable,
/// never in appsettings.json.
/// </remarks>
internal sealed class McpCodeAgent : IAsyncDisposable
{
    private const string EndpointKey = "AcaMcp:Endpoint";
    private const string ApiKeyKey = "AcaMcp:ApiKey";

    private readonly HttpClientTransport _transport;
    private McpClient? _client;
    private AIAgent? _agent;

    private McpCodeAgent(HttpClientTransportOptions options, ILoggerFactory loggerFactory)
    {
        // The SDK's default client follows redirects and would send the x-ms-apikey header to the new host.
#pragma warning disable CA2000 // The transport owns and disposes the client, which disposes its handler.
        var httpClient = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false });
#pragma warning restore CA2000
        _transport = new HttpClientTransport(options, httpClient, loggerFactory, ownsHttpClient: true);
    }

    /// <summary>
    /// Determines whether both MCP settings are present.
    /// </summary>
    /// <param name="configuration"></param>
    /// <returns></returns>
    public static bool IsConfigured(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration[EndpointKey])
        && !string.IsNullOrWhiteSpace(configuration[ApiKeyKey]);

    /// <summary>
    /// Connects to the MCP server and creates an agent that uses its tools.
    /// </summary>
    /// <param name="serviceProvider"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public static async Task<McpCodeAgent> CreateAsync(
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        var config = serviceProvider.GetRequiredService<IConfiguration>();
        var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();

        // The key travels in a header, so require TLS.
        if (!Uri.TryCreate(config[EndpointKey], UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"{EndpointKey} must be an absolute https URI.");
        }

        var apiKey = config[ApiKeyKey];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException($"{ApiKeyKey} configuration is missing.");
        }

        var chatClient = CodeAgent.CreateChatClient(serviceProvider);

        var result = new McpCodeAgent(
            new HttpClientTransportOptions
            {
                Endpoint = endpoint,
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["x-ms-apikey"] = apiKey },
            },
            loggerFactory);

        try
        {
            await result.ConnectAsync(chatClient, serviceProvider, loggerFactory, cancellationToken);
        }
        catch
        {
            await result.DisposeAsync();
            throw;
        }

        return result;
    }

    /// <summary>
    /// Executes code based on user input.
    /// </summary>
    /// <param name="userInput"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public async Task<AgentResponse> ExecuteCodeAsync(
        string userInput,
        CancellationToken cancellationToken)
    {
        return await _agent!.RunAsync(
            userInput,
            cancellationToken: cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync();
        }

        await _transport.DisposeAsync();
    }

    private async Task ConnectAsync(
        ChatClient chatClient,
        IServiceProvider serviceProvider,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        _client = await McpClient.CreateAsync(
            _transport,
            loggerFactory: loggerFactory,
            cancellationToken: cancellationToken);

        var tools = await _client.ListToolsAsync(cancellationToken: cancellationToken);

        _agent = chatClient.AsAIAgent(
            instructions: @"
                You are a code execution agent that runs code in a remote environment.
                Call `launchShell` once to get an `environmentId`, then reuse that `environmentId`
                for every `runPythonCodeInRemoteEnvironment` call. Do not launch another environment.",
            name: "McpCodeExecutionAgent",
            tools: [.. tools.Cast<AITool>()],
            loggerFactory: loggerFactory,
            services: serviceProvider);
    }
}
