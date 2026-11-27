# ASP.NET Hosting

ASP.NET Core hosting turns an agent runtime into HTTP endpoints for sessions, threads, content, streaming, middleware responses, and stored agent definitions.

Use hosting when a web app, TypeScript client, TUI, or another process needs to talk to HPD Agent over a boundary.

## What You Are Creating

`AddHPDAgent("getting-started-agent", definition, recipe)` creates one **hosted agent**. The
definition is the default agent; the recipe is the same `AgentBuilder` chain a console app uses,
including its stores. Hosting builds one `Agent` from them when the app starts, and that agent
serves every session and thread. It can also run additional stored agent definitions created over
HTTP; this first sample uses only the default agent, whose id is `getting-started-agent`.

The resulting identities form a hierarchy:

```text
ASP.NET application
└── hosted agent: getting-started-agent
    ├── default and stored agent definitions
    ├── sessions
    └── threads
```

See [Host Profiles And Agents](../concepts/host-profiles-and-agents.md) for the full model.

## Create A Web App

```bash
dotnet new web -n HpdAgentHost
cd HpdAgentHost
dotnet add package HPD-Agent.AspNetCore --version 0.9.7
dotnet add package HPD-Agent.Providers.OpenAI --version 0.9.7
```

Set an OpenAI API key:

```bash
export OPENAI_API_KEY="..."
```

## Add Program.cs

```csharp
using HPD.Agent;
using HPD.Agent.AspNetCore;
using HPD.Agent.Providers.OpenAI;

var builder = WebApplication.CreateBuilder(args);

var dataRoot = Path.Combine(Directory.GetCurrentDirectory(), ".hpd-hosting");

builder.Services.AddHPDAgent(
    "getting-started-agent",
    new AgentConfig
    {
        Name = "Getting Started Agent",
        SystemInstructions = "You are a hosted HPD Agent. Be concise and helpful."
    },
    agent => agent
        .WithOpenAI(model: "gpt-5-mini")
        .WithFileSessionStore(Path.Combine(dataRoot, "sessions"))
        .WithAgentStore(new JsonAgentStore(Path.Combine(dataRoot, "agents")), persistOnBuild: false));

var app = builder.Build();

app.MapGet("/", () => "HPD Agent is hosted.");

app.MapGroup("/hpd").MapHPDAgent("getting-started-agent");

app.Run();
```

Run it:

```bash
dotnet run
```

Verify the host is listening:

```bash
curl http://localhost:5000/
```

Expected:

```text
HPD Agent is hosted.
```

Before exposing hosted routes outside local development, decide how your app will handle authentication, authorization, CORS, storage durability, rate limits, and streaming client lifecycle.

## Send The First Request

The root endpoint only proves that ASP.NET started. Complete one hosted-agent flow to verify that
the hosted agent, session, thread, and model are wired together.

Create a session using the default agent:

```bash
curl -X POST http://localhost:5000/hpd/sessions \
  -H "Content-Type: application/json" \
  -d '{"agentId":"getting-started-agent"}'
```

Copy the returned session `id`, then list its threads:

```bash
curl http://localhost:5000/hpd/sessions/{sessionId}/threads
```

Copy the thread `id` from the returned `main` thread and submit a message:

```bash
curl -X POST \
  http://localhost:5000/hpd/agents/getting-started-agent/sessions/{sessionId}/threads/{threadId}/inputs \
  -H "Content-Type: application/json" \
  -d '{"text":"Explain what a hosted agent is in one sentence."}'
```

The request returns `202 Accepted`. Read authoritative control state:

```bash
curl \
  http://localhost:5000/hpd/agents/getting-started-agent/sessions/{sessionId}/threads/{threadId}/state
```

Open the committed event stream for transcript and live output:

```bash
curl -N \
  "http://localhost:5000/hpd/agents/getting-started-agent/sessions/{sessionId}/threads/{threadId}/events?after=1:0"
```

You have now exercised the hosted path end to end. The deeper [Hosted Streaming API](../guides/hosting/hosted-streaming-api.md) explains cursor recovery, steering, interruption, and middleware responses.

## What Happens

`AddHPDAgent(...)` registers a named hosted agent and installs the immutable provider composition
generated from the provider packages referenced by this application. A hosted service builds the
agent when the app starts and disposes it when the app stops.

The `AgentConfig` is the default agent. Its id is the registration name, `getting-started-agent`,
unless the recipe calls `WithAgentId(...)`.

The recipe is applied once to build the hosted runtime. `WithOpenAI(...)` selects the chat
provider. `WithFileSessionStore(...)` creates a segmented `FileSessionStore` for hosted sessions
and canonical thread journals, with a file-backed content store beside it.
`WithAgentStore(...)` stores agent definitions created over HTTP; this sample uses
`JsonAgentStore`. Without these calls the runtime uses in-memory stores.

`MapHPDAgent(...)` maps the built-in HPD Agent endpoints under `/hpd`.

Route `agentId` values select the default agent or a stored definition on the same runtime.
Unknown agent ids return `404` and are never synthesized.

When a hosted input request arrives, hosting resolves the route `agentId`, reserves thread-run ownership, commits the start fact, and queues the input into that runtime. The backend owns committed events, middleware responses, client tools, permissions, and interruptions. Hosted clients read control state from `/state` and use one `/events?after={appliedCursor}` SSE stream for catch-up and future commits. For the direct-run versus started-runtime model, see [Agent Runtime And Capabilities](../concepts/agent-runtime-and-capabilities.md).

## Next

At this point, the first path is complete: build an agent, stream it, add a tool, keep session history, save state, and host the runtime.

Choose a next track:

| Track | Start Here |
| --- | --- |
| Build a web client | [Hosted Streaming API](../guides/hosting/hosted-streaming-api.md) and [TypeScript Client Events](../guides/events/typescript-client.md) |
| Host multiple agents | [Host Profiles And Agents](../concepts/host-profiles-and-agents.md) and [Stored Agent Definitions](../guides/hosting/stored-agent-definitions.md) |
| Expose a workflow over HTTP | [ASP.NET Multi-Agent Workflows](../guides/hosting/multiagent-aspnet.md) |
| Add real tool surfaces | [Author A Tool Harness](../guides/tools/author-a-tool-harness.md), [MCP Servers](../guides/tools/mcp-servers.md), and [OpenAPI Tools](../guides/tools/openapi-tools.md) |
| Publish a contract or client | [ASP.NET OpenAPI Contracts](../guides/hosting/openapi-contract.md) |
| Add safety and control | [Middleware Overview](../guides/middleware/overview.md) and [Permissions Middleware](../guides/middleware/permissions.md) |
| Add orchestration | [Subagents](../guides/agents/subagents.md) and [Multi-Agent Overview](../guides/multi-agent/overview.md) |
| Ship the runtime | [ASP.NET Core Hosting](../guides/hosting/aspnet-core.md), [Stored Agent Definitions](../guides/hosting/stored-agent-definitions.md), and [Logging And Telemetry](../guides/observability/logging-and-telemetry.md) |

For a short orchestration tutorial, continue to [Build A Multi-Agent Workflow](agent-workflow.md).
