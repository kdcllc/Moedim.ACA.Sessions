
# Moedim.ACA.Sessions

Moedim.ACA.Sessions is a .NET library designed to simplify secure code execution, session management, and Azure token handling for cloud-native applications. It provides abstractions and implementations for interacting with remote code execution services, managing authentication tokens, and handling file uploads/downloads in distributed environments.

## Features

- Code execution (synchronous and asynchronous) in isolated sessions
- File upload, list, download, metadata and delete, including subdirectories
- Session get, list and delete (`ISessionManager`)
- Microsoft Entra authentication with `DefaultAzureCredential` or your own `TokenCredential`
- Typed errors (`SessionsException` with `StatusCode` and `ErrorCode`)
- Shell session pools (preview) with `IShellInterpreter` ([docs](https://github.com/kdcllc/Moedim.ACA.Sessions#shell-session-pools-preview))
- Custom container session pools with `ICustomContainerSessionClient` ([docs](https://github.com/kdcllc/Moedim.ACA.Sessions#custom-container-session-pools))

## Requirements

- .NET 10 (`net10.0`) or .NET 11 (`net11.0`). .NET 8 and .NET 9 support was dropped (end of support 2026-11-10).
- The **Azure ContainerApps Session Executor** role (`0fb8eba5-a2bb-4abe-b1c1-49dfad359bb0`) on the session pool.

## Installation

```bash
dotnet add package Moedim.ACA.Sessions
```

## Configuration

```json
{
  "ACASessions": {
    "AzureTokenProvider": {
      "RefreshBeforeMinutes": 5,
      "ManagedIdentityClientId": "<optional-client-id>"
    },
    "SessionsHttpClient": {
      "Endpoint": "https://{region}.dynamicsessions.io/subscriptions/{subscriptionId}/resourceGroups/{resourceGroup}/sessionPools/{sessionPoolName}",
      "ApiVersion": "2025-10-02-preview",
      "Scopes": [ "https://dynamicsessions.io/.default" ],
      "ValidateIdentifiers": true
    }
  }
}
```

**Breaking in 1.2.0:** endpoints must be `https`. Plain `http` is accepted only for loopback (`localhost`, `127.0.0.1`, `[::1]`); anything else throws `ArgumentException`.

`MaxExecutionTimeout` (default `"01:00:00"`, under `ACASessions:SessionsHttpClient`) is the longest execution timeout a request may ask for. Execution requests wait `TimeoutInSeconds` + 30 s per attempt.

## Usage Example

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moedim.ACA.Sessions;
using Moedim.ACA.Sessions.Models;

// configuration: your IConfiguration
var services = new ServiceCollection();
services.AddSingleton<IConfiguration>(configuration);
services.AddLogging();
services.AddACASessions(); // or AddACASessions(tokenCredential)

using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();
var interpreter = scope.ServiceProvider.GetRequiredService<ICodeInterpreter>();

var result = await interpreter.ExecuteAsync(new CodeExecutionRequest
{
    SessionId = SessionIdentifier.NewId(),
    Code = "print('Hello, ACA!')"
}, CancellationToken.None);

Console.WriteLine(result.Result?.StdOut);
```

## Security and limits

- Your application must create and own session identifiers; never let an LLM choose them. Use one random id per user or conversation.
- Maximum execution time is 220 seconds; maximum upload is 128 MB.
- Only GET and other safe methods are retried.

## Documentation

- [Full documentation](https://github.com/kdcllc/Moedim.ACA.Sessions#readme)
- [Example project](https://github.com/kdcllc/Moedim.ACA.Sessions/tree/master/src/Moedim.ACA.Sessions.Example)
- [REST reference](https://learn.microsoft.com/rest/api/data-plane/containerapps/)

## License

This project is licensed under the MIT License. See the [LICENSE](https://github.com/kdcllc/Moedim.ACA.Sessions/blob/master/LICENSE) file for details.

## Contributing

Contributions are welcome! Please open issues or submit pull requests via GitHub.
