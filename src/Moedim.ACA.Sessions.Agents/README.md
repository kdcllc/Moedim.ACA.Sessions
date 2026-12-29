# Moedim.ACA.Sessions.Agents (preview)

Preview Microsoft Agent Framework tools that give an AI agent a Python code interpreter backed by Azure Container Apps dynamic sessions. Built on [Moedim.ACA.Sessions](https://www.nuget.org/packages/Moedim.ACA.Sessions). This package is always published as a prerelease.

## Installation

```bash
dotnet add package Moedim.ACA.Sessions.Agents --prerelease
```

## Registration

```csharp
builder.Services.AddAIAgentsACASessions();  // also registers the core ACA Sessions services

// per request or per user, with the session id owned by your application
using var scope = provider.CreateScope();
var factory = scope.ServiceProvider.GetRequiredService<ICodeInterpreterPluginFactory>();
var tools = factory.Create(sessionId).AsAITools().ToList();
```

## Session ids are owned by the host

The host supplies the session id through `ICodeInterpreterPluginFactory.Create(sessionId)`. The model never chooses or sees a session id, so it cannot reach another session.

## Tools

- `ExecuteCode`: runs Python code in the bound session and returns the result.
- `ListFiles`: lists files and directories under `/mnt/data` as JSON, with an optional relative `path`.

Service failures (timeouts, open circuit, authentication, invalid responses, HTTP errors) are returned as a short JSON `{ "error", "message" }` result with no stack traces, URLs or tokens. Cancellation by the caller and fatal host errors propagate.

See the [repository](https://github.com/kdcllc/Moedim.ACA.Sessions) for full documentation.
