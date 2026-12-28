---
title: "ACA dynamic sessions: platform state (Dec 2026) vs. Moedim.ACA.Sessions"
topic: aca-sessions-platform-refresh
date: 2026-12-28
status: shipped
recheck_by: 2027-06-30
shipped_in: [1.1.0-preview.7, 1.1.0-preview.12, 1.1.0-preview.16]
goals: [ci-nuget-oidc-split, aca-core-api-refresh, aca-shell-custom-mcp]
supersedes: []
memory: [20261228T144558Z-a9c5bc87, 20261228T161831Z-ad8ba7c3]
---

# ACA dynamic sessions: platform state (Dec 2026) vs. Moedim.ACA.Sessions

## Question

What has changed in Azure Container Apps dynamic sessions (data plane, pool types, RBAC, ARM and the agent
ecosystem) since mid-2024 to late 2025? Which assumptions in the library are wrong, and what should it add, fix
or deprecate?

## Load-bearing conclusions

- The latest data-plane version is **`2025-10-02-preview`**. There is no GA data-plane version and no documented retirement date. The library's
  flat `executions` body and file schema already match it. Only the default `ApiVersion`, the README and the `rest/` samples are stale.
- Least-privilege RBAC is **Azure ContainerApps Session Executor** (`0fb8eba5-a2bb-4abe-b1c1-49dfad359bb0`) alone. Contributor is not needed.
- The app must own session identifiers. An LLM-facing tool must not take `sessionId` as a parameter, and must not expose
  download-to-host (the CVE-2026-25592 pattern in Semantic Kernel's `SessionsPythonPlugin`).
- The data-plane surface not yet covered: async execution (`executionType: Asynchronous`, `GET executions/{id}`,
  `Operation-Location`), `path`/`recursive` on files, file metadata and delete, `GET`/`DELETE session`, and `listSessions`
  (300 per page, `nextLink`).
- Pool types are `PythonLTS`, `NodeLTS` (preview), `Shell` (preview) and `CustomContainer` (a different host and a pass-through model).
  The limits are 220 s per execution (code interpreter), 128 MB per upload and 600 max concurrent sessions.
- .NET 8 and .NET 9 went out of support on 2026-11-10. .NET 10 LTS runs until 2028-11-14. Microsoft Agent Framework 1.0 went GA on 2026-04-03,
  and there is no built-in MAF ACA dynamic-sessions tool.
- Microsoft now suggests ACA **Sandboxes** (a separate product) for new projects. It has its own data plane and SDKs.

## Per-question findings

Confidence: **high** = documented by an official source · **medium** = several
independent sources agree · **low** = inferred or single community source.

### A. Data plane
- Versions: 2024-02-02-preview (legacy `code/execute` + `{"properties":…}`), 2024-10-02-preview (contract change to
  `executions` / flat), 2025-02-02-preview (adds session management), 2025-10-02-preview (latest) [1][2] — high.
- 2025-10-02-preview execute body: `timeoutInSeconds` (required), `code`, `codeInputType` (`Inline|InlineBase64|InlineText`),
  `executionType` (`Synchronous|Asynchronous`), `outputStreamsMaxLength` (default 4096),
  `returnJupyterFormatExecutionResult`, `useEmptyKernel`, and the Shell-only fields `shellCommand|execCommandAndArgs`, `stdin` [2] — high.
- Response: `{id, identifier, executionType, status(NotStarted|Running|Succeeded|Failed|Canceled), result{stdout, stderr, executionResult, executionTimeInMilliseconds}, error}` [3] — high.
- Files: `POST files[&path]` (multipart `file`), `GET files[&path&recursive]` → `{value, nextLink}`,
  `GET files/{name}/content[&path]`, `GET files/{name}`; the Delete op exists but its **path is unverified** [4] — high / low (delete).
- Sessions: `DELETE session` (204), `GET session` (`expiresAt` vs `expireAt` is disputed), `GET listSessions?skip=` [5] — medium.
- Identifier: the sources conflict. The safe client rule is 4–128 chars of `[A-Za-z0-9_-]`, case-sensitive — medium.
- Errors use the `Azure.Core.Foundations.ErrorResponse` envelope plus the `x-ms-error-code` header. 429/`Retry-After` is **undocumented** — high / unknown.
- The spec uses PascalCase enums. The library's `[JsonPropertyName]` on enum members is ignored by `JsonStringEnumConverter`, so
  it most likely already emits PascalCase (to be pinned by a test) — medium.

### B. Capabilities
- Egress setting (`EgressDisabled` default), managed identity inside custom containers, container probes, and a platform MCP server
  (`mcpServerSettings`, `x-ms-apikey`, Python and Shell pools, preview) [6] — high.
- Custom containers: host `https://{pool}.{envId}.{region}.azurecontainerapps.io`, path pass-through and
  `.management/{getSession,listSessions,stopSession}` [7] — high.

### C. Auth
- Scope `https://dynamicsessions.io/.default`. Sovereign clouds are undocumented, so make the endpoint and scope configurable — high / unknown.
- A user-assigned MI works (shell tutorial). The pool does not bind identifiers to users [8] — high.

### D. ARM / IaC
- Latest `Microsoft.App/sessionPools` versions: 2026-07-01 (GA) and 2026-03-02-preview. AVM `avm/res/app/session-pool` pins 2025-07-01.
  The azurerm resource exists only as PR #33083, with merge status unknown — medium.

### E. Ecosystem
- MAF 1.0 GA (2026-04-03). The renames `AgentRunResponse`→`AgentResponse` and `CreateAIAgent`→`AsAIAgent` are **to verify**. Exact latest
  package versions are unverified — medium / low.

### F. Billing
- $0.03 per session-hour for built-in containers, billed in 1-hour increments — medium.

## Decisions

- **Adopted:** NuGet publishing moves from an API key to OIDC Trusted Publishing (`NuGet/login@v1`, `vars.NUGET_USER`). It is implemented
  in `.github/workflows/publish.yml`, and the job split and environment are pending (record 20261228T143742Z-6f8638a9).
- **Adopted:** net10.0 only; data plane 2025-10-02-preview; host-bound agent session ids; Session Executor role only (PR #7).
- **Adopted:** Shell pools, custom container client, MCP server example via ModelContextProtocol.Core 2.5.0 (PR #8).
- **Adopted:** rest/ samples rewritten for 2025-10-02-preview.
- **Rejected (for now):** ACA Sandboxes adapter; the library stays "dynamic sessions only".
- **Corrected by Learn (2026-12-28):** listSessions returns `sessions` (custom container `.management/listSessions` returns `value`); Session uses `expireAt` (custom container uses `expiresAt`); file delete is `DELETE files/{name}` → 204.

## Open questions

- The exact file Delete path, whether `stopSession` exists in 2025-10-02-preview, and the `SessionView` expiry field name.
- Enum and identifier case sensitivity, the metrics header names, and 429 semantics.
- Exact current stable versions of the MAF, M.E.AI, Azure.AI.OpenAI and Azure.Identity packages.
- Sandboxes GA status and its final .NET package name.

## Sources

1. [Azure REST API specs inventory](https://azure.github.io/azure-sdk/releases/latest/all/specs.html) — Azure SDK, accessed 2026-12-28
2. [Code Execution – Execute (2025-10-02-preview)](https://learn.microsoft.com/rest/api/data-plane/containerapps/code-execution/execute?view=rest-data-plane-containerapps-2025-10-02-preview) — Microsoft Learn
3. [Code Execution – Get (2025-10-02-preview)](https://learn.microsoft.com/en-us/rest/api/data-plane/containerapps/code-execution/get?view=rest-data-plane-containerapps-2025-10-02-preview) — Microsoft Learn
4. [Session Resource Files (2025-10-02-preview)](https://learn.microsoft.com/en-us/rest/api/data-plane/containerapps/session-resource-files/upload?view=rest-data-plane-containerapps-2025-10-02-preview) — Microsoft Learn
5. [Serverless code interpreter sessions](https://learn.microsoft.com/en-us/azure/container-apps/sessions-code-interpreter) — Microsoft Learn
6. [Use MCP with dynamic sessions (Python)](https://learn.microsoft.com/en-us/azure/container-apps/sessions-tutorial-python-mcp) — Microsoft Learn
7. [Custom container sessions](https://learn.microsoft.com/en-us/azure/container-apps/sessions-custom-container) — Microsoft Learn
8. [Use dynamic sessions](https://learn.microsoft.com/en-us/azure/container-apps/sessions-usage) — Microsoft Learn
9. [ACA Sandboxes overview](https://learn.microsoft.com/en-us/azure/container-apps/sandboxes-overview) — Microsoft Learn
10. [GHSA-2ww3-72rp-wpp4 / CVE-2026-25592](https://github.com/advisories/GHSA-2ww3-72rp-wpp4) — GitHub, 2026-02-06

Full report: `_memory/work/research/aca-sessions-platform-refresh/report.md` (scratch).
