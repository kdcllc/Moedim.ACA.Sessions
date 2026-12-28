using Azure.AI.OpenAI;
using Azure.Core;
using Azure.Identity;
using Microsoft.Agents.AI;
using Moedim.ACA.Sessions.Agents;
using OpenAI.Chat;

namespace Moedim.ACA.Sessions.Example;

/// <summary>
/// Agent that can execute code via the Code Interpreter plugin.
/// </summary>
internal sealed class CodeAgent
{
    private readonly AIAgent _agent;

    /// <summary>
    /// Initializes a new instance of the <see cref="CodeAgent"/> class.
    /// </summary>
    /// <param name="serviceProvider"></param>
    public CodeAgent(IServiceProvider serviceProvider)
    {
        var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
        var chatClient = CreateChatClient(serviceProvider);

        // One session per agent instance; the host picks it, never the model.
        var plugin = serviceProvider.GetRequiredService<ICodeInterpreterPluginFactory>()
            .Create(SessionIdentifier.NewId());

        _agent = chatClient.AsAIAgent(
            instructions: @"
                You are a code execution agent that can run Python code snippets using the Code Interpreter service.
                Always use the provided tools to execute code and to list files.
                When code requires creation of files use the following path `/mnt/data` for creation.",
            name: "CodeExecutionAgent",
            tools: [.. plugin.AsAITools()],
            loggerFactory: loggerFactory,
            services: serviceProvider);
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
        var response = await _agent.RunAsync(
            userInput,
            cancellationToken: cancellationToken);

        return response;
    }

    /// <summary>
    /// Creates the Azure OpenAI chat client used by the example agents.
    /// </summary>
    /// <param name="serviceProvider"></param>
    /// <returns></returns>
    internal static ChatClient CreateChatClient(IServiceProvider serviceProvider)
    {
        var config = serviceProvider.GetRequiredService<IConfiguration>();

        var endpoint = config["AzureOpenAI:Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new InvalidOperationException("AzureOpenAI:Endpoint configuration is missing.");
        }

        var deploymentName = config["AzureOpenAI:DeploymentName"];
        if (string.IsNullOrWhiteSpace(deploymentName))
        {
            throw new InvalidOperationException("AzureOpenAI:DeploymentName configuration is missing.");
        }

        var credential = serviceProvider.GetService<TokenCredential>() ?? new DefaultAzureCredential();

        return new AzureOpenAIClient(new Uri(endpoint), credential)
            .GetChatClient(deploymentName);
    }
}
