
# Moedim.ACA.Sessions.Example

This is a sample console application demonstrating how to use the Moedim.ACA.Sessions library in a real-world scenario. It showcases best practices for dependency injection, configuration, and logging in .NET console apps.

## Features

- Custom `AppHost` for out-of-the-box Dependency Injection support
- Integrated `Serilog` logging from start to finish
- Single configuration for the lifetime of the application
- Example usage of Moedim.ACA.Sessions for remote code execution and session management

## Getting Started

Requires the .NET 11 SDK (the example targets `net11.0`).

1. Clone the repository and navigate to the example app directory:

```bash
cd src/Moedim.ACA.Sessions.Example
```

1. Restore dependencies:

```bash
dotnet restore
```

1. Run the example:

```bash
dotnet run
```

## How It Works

The example app configures dependency injection and logging, then runs a code execution agent. See `Program.cs`, `Main.cs` and `CodeAgent.cs` for implementation details.

- The host creates the session id (`SessionIdentifier.NewId()`) and binds it with `ICodeInterpreterPluginFactory.Create(sessionId)`; the model never chooses it.
- Azure OpenAI is authenticated with a `TokenCredential`, not a pre-fetched static token.

## MCP demo (preview)

After the code interpreter agent, the example runs a second agent that uses the session pool's [platform MCP server](../../README.md#platform-mcp-server-preview). It is skipped unless both `AcaMcp:Endpoint` and `AcaMcp:ApiKey` are set.

Prerequisites:

- The session pool has the MCP server enabled (`mcpServerSettings.isMCPServerEnabled: true`).
- The existing `AzureOpenAI` and `ACASessions` configuration is still required.
- You have the pool's MCP endpoint and API key ([how to get them](../../README.md#platform-mcp-server-preview)).

Set the two values with user secrets, from the repository root:

```bash
dotnet user-secrets set "AcaMcp:Endpoint" "<mcp-server-endpoint>" --project src/Moedim.ACA.Sessions.Example
dotnet user-secrets set "AcaMcp:ApiKey" "<api-key>" --project src/Moedim.ACA.Sessions.Example
```

Or with environment variables:

```bash
export AcaMcp__Endpoint="<mcp-server-endpoint>"
export AcaMcp__ApiKey="<api-key>"
```

The API key is a secret. Never put it in appsettings.json or commit it.

Run it (user secrets are loaded in the `Development` environment):

```bash
DOTNET_ENVIRONMENT=Development dotnet run --project src/Moedim.ACA.Sessions.Example
```

## Related Resources

- [Moedim.ACA.Sessions Library](../Moedim.ACA.Sessions/README.md)
- [Bet.Extensions.Templating](https://github.com/kdcllc/Bet.Extensions.Templating)

## License

This project is licensed under the MIT License. See the [LICENSE](../../LICENSE) file for details.
