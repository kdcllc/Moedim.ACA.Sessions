# Moedim.ACA.Sessions

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/Moedim.ACA.Sessions/master/LICENSE)
[![NuGet](https://img.shields.io/nuget/v/Moedim.ACA.Sessions.svg)](https://www.nuget.org/packages?q=Moedim.ACA.Sessions)
![Nuget](https://img.shields.io/nuget/dt/Moedim.ACA.Sessions)

Documentation site: <https://kdcllc.github.io/Moedim.ACA.Sessions/>

![Stand With Israel](./img/IStandWithIsrael.png)

> This is a Hebrew word that translates "feast" or "appointed time."
> "Appointed times" refers to HaSham's festivals in Vayikra/Leviticus 23rd.
> The feasts are "signals and signs" to help us know what is on the heart of HaShem.

**A C# library for Azure Container Apps dynamic sessions - enabling secure, isolated code execution for AI agents and applications.**

## 🚀 Overview

Moedim.ACA.Sessions provides a robust C# wrapper around Azure Container Apps' serverless code interpreter sessions, designed specifically for integration with **Agentic AI frameworks** where AI agents need to execute code safely and securely. This library enables AI agents to:

- Execute Python code in isolated, sandboxed environments
- Create and manipulate files (including PowerPoint presentations, Excel files, charts, etc.)
- Process data and generate visualizations
- Install and use popular Python packages (NumPy, pandas, matplotlib, etc.)
- Maintain session state across multiple code executions

## Hire me

Please send [email](mailto:info@kingdavidconsulting.com) if you consider to **hire me**.

[![buymeacoffee](https://www.buymeacoffee.com/assets/img/custom_images/orange_img.png)](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```bash
    dotnet add package Moedim.ACA.Sessions
```

To use the AI agent tools (Microsoft Agent Framework), install the Agents package. It is always a prerelease: a stable version number gets a `-preview` suffix (for example `1.2.0` becomes `1.2.0-preview`), a version that already has a prerelease label is kept as is, so `--prerelease` is required:

```bash
    dotnet add package Moedim.ACA.Sessions.Agents --prerelease
```

## Requirements

- .NET 10 (`net10.0`) or .NET 11 (`net11.0`). .NET 8 and .NET 9 support was dropped; both reach end of support on 2026-11-10.
- An Azure Container Apps session pool (Python code interpreter) and its pool management endpoint.

> **Breaking in 1.2.0: endpoints must be https.** `SessionsHttpClientOptions.Endpoint` and `CustomContainerSessionOptions.Endpoint` must use `https`. Plain `http` is accepted only for loopback (`localhost`, `127.0.0.1`, `[::1]`). Any other `http` endpoint throws `ArgumentException`, including during configuration binding.

## Support matrix

Target frameworks and support dates ([.NET support policy](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)):

| TFM | Release type | End of support |
| --- | --- | --- |
| `net10.0` | LTS | 2028-11-14 |
| `net11.0` | STS | 2028-11-14 |

Dependency versions per TFM (from `Directory.Packages.props`):

| Package | `net10.0` | `net11.0` |
| --- | --- | --- |
| Microsoft.Extensions.* (DependencyInjection, Http, Options, Configuration; Hosting in the Example) | 10.0.16 | 11.0.1 |
| Microsoft.Extensions.Http.Resilience | 10.11.1 | 11.1.0 |
| Microsoft.Agents.AI.OpenAI (Agents package) | 1.29.0 | 1.29.0 |
| Microsoft.Extensions.AI.OpenAI (Agents package) | 11.1.0 | 11.1.0 |
| Azure.Identity | 1.21.0 | 1.21.0 |

On `net10.0`, the Agents package pulls Microsoft.Extensions 11.x abstractions transitively through the Microsoft.Extensions.AI 11.x line (Microsoft.Agents.AI). The core package stays on 10.0.x for `net10.0`.

Build and service requirements:

| Item | Value |
| --- | --- |
| .NET SDK | `global.json` `11.0.100`, `rollForward` `latestFeature`, `allowPrerelease` false (CI installs 10.0.x and 11.0.x) |
| ACA data-plane API | `2025-10-02-preview` |
| Pool types | `PythonLTS`, `NodeLTS` (preview), `Shell` (preview), `CustomContainer` |

Packages:

| Package | Targets | Status |
| --- | --- | --- |
| `Moedim.ACA.Sessions` | `net10.0;net11.0` | Stable (from `master`, 1.2.0) |
| `Moedim.ACA.Sessions.Agents` | `net10.0;net11.0` | Preview (always a prerelease; `-preview` on stable versions) |

## Projects

- [`Moedim.ACA.Sessions`](./src/Moedim.ACA.Sessions) - actual library
- [`Moedim.ACA.Sessions.Agents`](./src/Moedim.ACA.Sessions.Agents) - AI agent tools (Microsoft Agent Framework)
- [`Moedim.ACA.Sessions.Example`](./src/Moedim.ACA.Sessions.Example/) - usage

## Shell session pools (preview)

For session pools of type `Shell`, point `ACASessions:SessionsHttpClient:Endpoint` at the shell pool and use `IShellInterpreter`. `AddACASessions()` registers it (or call `AddShellInterpreter()` next to the other registrations).

```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moedim.ACA.Sessions;
using Moedim.ACA.Sessions.Models;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddACASessions();
using var host = builder.Build();

// IShellInterpreter is scoped: resolve it from a scope
using var scope = host.Services.CreateScope();
var shell = scope.ServiceProvider.GetRequiredService<IShellInterpreter>();
var sessionId = SessionIdentifier.NewId();

// A command line run in Bash, with optional standard input
var result = await shell.ExecuteAsync(new ShellExecutionRequest
{
    SessionId = sessionId,
    ShellCommand = "tr a-z A-Z",
    Stdin = "hello",
    TimeoutInSeconds = 60
}, CancellationToken.None);

Console.WriteLine($"{result.ExitCode} {result.Succeeded} {result.StdOut} {result.StdErr}");

// A program and its arguments
var listing = await shell.ExecuteAsync(new ShellExecutionRequest
{
    SessionId = sessionId,
    ExecCommandAndArgs = ["ls", "-la", "/mnt/data"]
}, CancellationToken.None);

Console.WriteLine(listing.StdOut);
```

- Set exactly one of `ShellCommand` and `ExecCommandAndArgs`.
- A non-zero exit code does not throw. Check `ExitCode` or `Succeeded` (`ExitCode == 0`).
- The file APIs of `ICodeInterpreter` (upload, list, download, delete) work the same with shell pools.
- Shell `TimeoutInSeconds` may be as high as `MaxExecutionTimeout` (default 60 minutes). A larger value throws `ArgumentOutOfRangeException` before the request is sent. See [Configuration](#configuration).

## Custom container session pools

A custom container pool forwards your HTTP requests to your own container. Its endpoint has the form `https://{pool}.{environmentId}.{region}.azurecontainerapps.io`. It uses the same Entra token and **Azure ContainerApps Session Executor** role.

```json
{
  "ACASessions": {
    "CustomContainer": {
      "Endpoint": "https://{pool}.{environmentId}.{region}.azurecontainerapps.io",
      "ManagementApiVersion": "2025-02-02-preview",
      "Scopes": [ "https://dynamicsessions.io/.default" ],
      "ValidateIdentifiers": true
    }
  }
}
```

`AddACASessions()` does not register this client; call `AddACASessionsCustomContainer()`.

```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moedim.ACA.Sessions;
using Moedim.ACA.Sessions.Models;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddACASessionsCustomContainer();
using var host = builder.Build();

using var scope = host.Services.CreateScope();
var client = scope.ServiceProvider.GetRequiredService<ICustomContainerSessionClient>();
var sessionId = SessionIdentifier.NewId();

// Pass-through: a relative path on your container
using var request = new HttpRequestMessage(HttpMethod.Get, "api/health?verbose=true");
using var response = await client.SendAsync(sessionId, request, CancellationToken.None);

Console.WriteLine($"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");

// Session lifecycle
SessionInfo session = await client.GetSessionAsync(sessionId, CancellationToken.None);

await foreach (var item in client.ListSessionsAsync())
{
    Console.WriteLine($"{item.Identifier} expires {item.ExpireAt}");
}

await client.StopSessionAsync(sessionId, CancellationToken.None);
```

- `SendAsync` accepts a relative path only (no leading `/`, no `..`). The client adds `identifier` and the bearer token; do not set `identifier` yourself.
- A non-success status code from `SendAsync` is not thrown. The caller checks and disposes the response.
- Redirects are not followed: a 3xx response is returned to the caller as-is. If your app registers its own primary `HttpMessageHandler` for these clients after `AddACASessions*()`, keep `AllowAutoRedirect = false` on it.
- `GetSessionAsync`, `ListSessionsAsync` and `StopSessionAsync` use management `api-version` `2025-02-02-preview` and throw `SessionsException` on a non-success status.
- The typed execution and file APIs are not available for custom container pools.

## Platform MCP server (preview)

Python and Shell session pools can expose a platform-managed [MCP](https://modelcontextprotocol.io) server. This is an Azure feature; the library adds no API for it.

1. Enable it on the pool (ARM `2025-10-02-preview`): `"mcpServerSettings": { "isMCPServerEnabled": true }`.
2. Get the endpoint and the API key:

   ```bash
   POOL_URL="https://management.azure.com/subscriptions/<subscription-id>/resourceGroups/<resource-group>/providers/Microsoft.App/sessionPools/<session-pool-name>"

   az rest --method GET --url "$POOL_URL?api-version=2025-10-02-preview" \
     --query properties.mcpServerSettings.mcpServerEndpoint -o tsv

   az rest --method POST --url "$POOL_URL/fetchMCPServerCredentials?api-version=2025-10-02-preview" \
     --query apiKey -o tsv
   ```

3. Send the key in the `x-ms-apikey` header. The key is a secret.

The server offers the tools `launchShell`, `runPythonCodeInRemoteEnvironment` and `runShellCommandInRemoteEnvironment`.

The example app reads `AcaMcp:Endpoint` and `AcaMcp:ApiKey`. Set them with the environment variables `AcaMcp__Endpoint` and `AcaMcp__ApiKey` or with `dotnet user-secrets`, never in appsettings.json. See the [example README](./src/Moedim.ACA.Sessions.Example/README.md).

The following mirrors [`McpCodeAgent`](./src/Moedim.ACA.Sessions.Example/McpCodeAgent.cs) with the `ModelContextProtocol.Core` 2.5.0 client and Microsoft Agent Framework. It assumes an `OpenAI.Chat.ChatClient chatClient`, for example from `AzureOpenAIClient.GetChatClient`.

```csharp
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using OpenAI.Chat;

var endpoint = Environment.GetEnvironmentVariable("AcaMcp__Endpoint")!;
var apiKey = Environment.GetEnvironmentVariable("AcaMcp__ApiKey")!;

// Do not follow redirects: the default handler would replay x-ms-apikey to the redirect target.
var httpClient = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false });

await using var transport = new HttpClientTransport(
    new HttpClientTransportOptions
    {
        Endpoint = new Uri(endpoint), // must be https: the key travels in a header
        TransportMode = HttpTransportMode.StreamableHttp,
        AdditionalHeaders = new Dictionary<string, string> { ["x-ms-apikey"] = apiKey }
    },
    httpClient,
    loggerFactory: null,
    ownsHttpClient: true);

await using var mcp = await McpClient.CreateAsync(transport);
var tools = await mcp.ListToolsAsync();

AIAgent agent = chatClient.AsAIAgent(
    instructions: "Call launchShell once and reuse its environmentId for every later call.",
    name: "McpCodeExecutionAgent",
    tools: [.. tools.Cast<AITool>()]);

Console.WriteLine(await agent.RunAsync("Use Python to compute the first 10 Fibonacci numbers."));
```

**MCP or the library plugin?**

- **MCP server:** API key authentication without Entra, and tools managed by the platform. Anyone holding the key can use the pool.
- **Library plugin** (`ICodeInterpreterPluginFactory`): Microsoft Entra and RBAC, session ids bound by your application, and typed .NET APIs.

## Configuration

appsettings.json

```json
{
  "ACASessions": {
    "AzureTokenProvider": {
      "RefreshBeforeMinutes": 5,
      "ManagedIdentityClientId": "<user-assigned-identity-client-id>"
    },
    "SessionsHttpClient": {
      "Endpoint": "https://{region}.dynamicsessions.io/subscriptions/{subscriptionId}/resourceGroups/{resourceGroup}/sessionPools/{sessionPoolName}",
      "ApiVersion": "2025-10-02-preview",
      "Scopes": [
        "https://dynamicsessions.io/.default"
      ],
      "ValidateIdentifiers": true
    }
  }
}
```

Omit `ManagedIdentityClientId` unless you use a user-assigned managed identity.
`ValidateIdentifiers` requires session ids to match `^[A-Za-z0-9_-]{4,128}$`.

### Timeouts

- `ACASessions:SessionsHttpClient:MaxExecutionTimeout` is the longest execution timeout a request may ask for. It defaults to 60 minutes, uses `TimeSpan` format (for example `"01:00:00"`) and must be greater than zero. A shell `TimeoutInSeconds` above it throws `ArgumentOutOfRangeException` before sending. Code-interpreter executions stay capped at 220 seconds (platform limit).
- Per-request timeouts: an execution request (code or shell) waits `TimeoutInSeconds` + 30 s per attempt, and at most the larger of attempt + 60 s and 300 s in total. Requests without an execution timeout keep 240 s per attempt and 300 s in total.
- Caller cancellation is honored.

```json
{ "ACASessions": { "SessionsHttpClient": { "MaxExecutionTimeout": "01:00:00" } } }
```

## 🔐 Authentication

Assign only the **Azure ContainerApps Session Executor** role (`0fb8eba5-a2bb-4abe-b1c1-49dfad359bb0`), scoped to the session pool:

```bash
az role assignment create \
  --assignee-object-id <principal-object-id> \
  --assignee-principal-type ServicePrincipal \
  --role 0fb8eba5-a2bb-4abe-b1c1-49dfad359bb0 \
  --scope /subscriptions/<subscription-id>/resourceGroups/<resource-group>/providers/Microsoft.App/sessionPools/<session-pool-name>
```

Use `--assignee-principal-type User` for your own account during development.

The library uses a `TokenCredential` registered in DI, otherwise `DefaultAzureCredential`. To pass your own:

```csharp
using Azure.Identity;

services.AddACASessions(new ManagedIdentityCredential(
    ManagedIdentityId.FromUserAssignedClientId("<client-id>")));
```

To get a token for manual REST calls:

```bash
az account get-access-token --resource https://dynamicsessions.io --query accessToken -o tsv
```

## 💻 Usage Examples

### Basic code execution

```csharp
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moedim.ACA.Sessions;
using Moedim.ACA.Sessions.Models;

// Register all ACA Sessions services
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddACASessions();
builder.Services.AddScoped<DataAnalysisAgent>();
using var host = builder.Build();

// The application creates and owns the session id
var sessionId = SessionIdentifier.NewId();

using (var scope = host.Services.CreateScope())
{
    var agent = scope.ServiceProvider.GetRequiredService<DataAnalysisAgent>();
    Console.WriteLine(await agent.AnalyzeDataAsync("a,b\n1,2", sessionId));
}

public class DataAnalysisAgent
{
    private readonly ICodeInterpreter _codeInterpreter;

    public DataAnalysisAgent(ICodeInterpreter codeInterpreter)
    {
        _codeInterpreter = codeInterpreter;
    }

    public async Task<string> AnalyzeDataAsync(string csvData, string sessionId)
    {
        // Upload CSV data
        await _codeInterpreter.UploadFileAsync(new FileUploadRequest
        {
            SessionId = sessionId,
            FileName = "data.csv",
            FileContent = Encoding.UTF8.GetBytes(csvData)
        }, CancellationToken.None);

        // Analyze data and create visualization
        var analysisCode = """
            import pandas as pd
            import matplotlib.pyplot as plt
            import json

            # Load and analyze data
            df = pd.read_csv('/mnt/data/data.csv')

            # Generate summary statistics
            summary = {
                'total_rows': len(df),
                'columns': list(df.columns),
                'numeric_summary': df.describe().to_dict()
            }

            # Create visualization
            df.hist(bins=20, figsize=(12, 8))
            plt.suptitle('Data Distribution')
            plt.tight_layout()
            plt.savefig('/mnt/data/analysis_chart.png', dpi=300, bbox_inches='tight')

            # Save analysis results
            with open('/mnt/data/analysis_results.json', 'w') as f:
                json.dump(summary, f, indent=2)

            print("Analysis complete!")
            print(f"Dataset contains {len(df)} rows and {len(df.columns)} columns")
            """;

        var result = await _codeInterpreter.ExecuteAsync(new CodeExecutionRequest
        {
            SessionId = sessionId,
            Code = analysisCode
        }, CancellationToken.None);

        return result.ToString();
    }
}
```

The snippets below assume an `ICodeInterpreter codeInterpreter`, an `ISessionManager sessionManager`, a `sessionId` and a `cancellationToken`.

### Asynchronous execution

```csharp
var started = await codeInterpreter.ExecuteAsync(new CodeExecutionRequest
{
    SessionId = sessionId,
    Code = "import time; time.sleep(60); print('done')",
    CodeExecutionType = CodeExecutionType.Asynchronous,
    TimeoutInSeconds = 120
}, cancellationToken);

// Polls every second (when pollInterval is null) until the status is terminal
var finished = await codeInterpreter.WaitForExecutionAsync(sessionId, started.Id, null, cancellationToken);

if (finished.Status == CodeExecutionStatus.Succeeded)
{
    Console.WriteLine(finished.Result?.StdOut);
}
```

### Files in a subdirectory

```csharp
using System.Text;

await codeInterpreter.UploadFileAsync(new FileUploadRequest
{
    SessionId = sessionId,
    FileName = "data.csv",
    FileContent = Encoding.UTF8.GetBytes("a,b\n1,2"),
    Path = "reports"
}, cancellationToken);

var files = await codeInterpreter.ListFilesAsync(new FileListRequest
{
    SessionId = sessionId,
    Path = "reports",
    Recursive = true
}, cancellationToken);

await codeInterpreter.DeleteFileAsync(new FileDeleteRequest
{
    SessionId = sessionId,
    RemoteFileName = "data.csv",
    Path = "reports"
}, cancellationToken);
```

### Session management

```csharp
SessionInfo session = await sessionManager.GetSessionAsync(sessionId, cancellationToken);

await foreach (var item in sessionManager.ListSessionsAsync(cancellationToken))
{
    Console.WriteLine($"{item.Identifier} expires {item.ExpireAt}");
}

await sessionManager.DeleteSessionAsync(sessionId, cancellationToken);
```

### Error handling

A non-success response throws `SessionsException`, which derives from `HttpRequestException`.

```csharp
try
{
    await codeInterpreter.ListFilesAsync(sessionId, cancellationToken);
}
catch (SessionsException ex)
{
    Console.WriteLine($"{ex.StatusCode} {ex.ErrorCode}: {ex.ErrorMessage} (request {ex.RequestId})");
}
```

## Security

- **The application owns session identifiers.** Anyone who knows an identifier in your pool can reach that session through your app. Never let an LLM or an end user choose it. Create one random id (`SessionIdentifier.NewId()`) per user or conversation and keep the mapping on the server.
- **Agent tools are bound to one session.** The host supplies the id through `ICodeInterpreterPluginFactory.Create(sessionId)`. The plugin exposes only `ExecuteCode` and `ListFiles`, and neither takes a session id.

  ```csharp
  using Moedim.ACA.Sessions;
  using Moedim.ACA.Sessions.Agents;

  builder.Services.AddAIAgentsACASessions();
  var app = builder.Build();

  // The factory is scoped: resolve it from a scope, not from the root provider.
  using var scope = app.Services.CreateScope();
  var factory = scope.ServiceProvider.GetRequiredService<ICodeInterpreterPluginFactory>();
  var plugin = factory.Create(SessionIdentifier.NewId());
  var tools = plugin.AsAITools();
  ```

- **Tool errors.** If the client throws `InvalidOperationException` or `NotSupportedException`, the agent tool returns the error `{"error":"InvalidOperation","message":<generic>}` to the model. Cancellation and fatal exceptions such as `ObjectDisposedException` still propagate.
- **No host file system tools.** No tool reads or writes files on the machine running your application, so model output cannot choose host paths. CVE-2026-25592 in Semantic Kernel's `SessionsPythonPlugin` is the motivating example.

## Limits

- Code execution: at most 220 seconds (`TimeoutInSeconds`, default 100).
- File upload: at most 128 MB.
- Retries apply only to GET and other safe methods. Execute, upload and delete are never retried.
- Resilience timeouts surface as Polly `TimeoutRejectedException`, not `TaskCanceledException`.
- `SanitizeInput` also applies to `InlineBase64` code; set `SanitizeInput = false` for base64 input.
- `ListFilesAsync` and `ListSessionsAsync` stop with `InvalidOperationException` after 1000 pages, or when the service returns a `nextLink` to another host or one already followed.
- `WaitForExecutionAsync` requires a poll interval greater than zero (or `null` for one second).

## Development workflow

This repository uses GitHub Flow with only `master` and short-lived feature branches.

1. Branch from `master` as `feat/<name>` or `fix/<name>`.
2. Open a PR into `master`. `PR CI` builds and tests it on .NET 10 and .NET 11.
3. Merging the PR publishes a **stable** NuGet release and a GitHub release. GitVersion picks the version: the patch number goes up by default, and `+semver: minor` or `+semver: major` in a commit message bumps further.
4. To try a package before merging, run the **Publish CI/CD** workflow manually on your `feat/*` or `fix/*` branch. It publishes a prerelease such as `1.1.1-fix-http-endpoints.42`, without a tag. Manual runs on other branches are skipped.

Packages are published with NuGet Trusted Publishing (OIDC) from the `nuget` GitHub environment, so the repository stores no NuGet API key.

## References

- [Serverless code interpreter sessions in Azure Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/sessions-code-interpreter)
- [Data-plane REST reference](https://learn.microsoft.com/rest/api/data-plane/containerapps/)
- [Use sessions in Azure Container Apps](https://learn.microsoft.com/azure/container-apps/sessions-usage)
