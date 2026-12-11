# ASP.NET Hosting

ASP.NET Core hosting turns an agent runtime into HTTP endpoints for sessions, threads, content, streaming, middleware responses, and stored agent definitions.

Use hosting when a web app, TypeScript client, TUI, or another process needs to talk to HPD Agent over a boundary.

## What You Are Creating

`AddHPDAgentRuntime("getting-started", recipe)` creates one **hosted runtime**. The recipe is the
same `AgentRuntimeBuilder` chain a console app uses, including its agents and stores. Hosting builds
one `AgentRuntime` from it when the app starts, and that runtime serves every session and thread.
It can also run stored agent definitions created over HTTP; this first sample uses only the one code
agent the recipe registers, `assistant`, which is the runtime's default agent.

The resulting identities form a hierarchy:

```text
ASP.NET application
└── hosted runtime: getting-started
    ├── AgentRuntime
    ├── code agent assistant (default) and stored agent definitions
    ├── sessions
    └── threads
```

See [Hosted Runtimes And Agents](../concepts/hosted-runtimes-and-agents.md) for the full model.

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

var definition = new AgentConfig { Name = "Getting Started Agent" }
    .WithOpenAI(model: "gpt-5-mini")
    .WithInstructions("You are a hosted HPD Agent. Be concise and helpful.");

builder.Services.AddHPDAgentRuntime("getting-started", runtime => runtime
    .AddAgent("assistant", definition)
    .WithFileSessionStore(Path.Combine(dataRoot, "sessions"))
    .WithAgentStore(new JsonAgentStore(Path.Combine(dataRoot, "agents"))));

var app = builder.Build();

app.MapGet("/", () => "HPD Agent is hosted.");

app.MapGroup("/hpd").MapHPDAgent("getting-started");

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
the runtime, session, thread, and model are wired together.

Create a session:

```bash
curl -X POST http://localhost:5000/hpd/sessions \
  -H "Content-Type: application/json" \
  -d '{}'
```

The response is the session. Copy its `id` as the session id and its `firstThreadId` as the thread
id: creating a session also creates its first thread. You can list the session's threads with:

```bash
curl http://localhost:5000/hpd/sessions/{sessionId}/threads
```

Submit a message to the first thread. The input names no
agent, so the runtime's default agent, `assistant`, answers; add `"agentId"` to the body
to run another agent of the runtime:

```bash
curl -X POST \
  http://localhost:5000/hpd/sessions/{sessionId}/threads/{threadId}/inputs \
  -H "Content-Type: application/json" \
  -d '{"text":"Explain what a hosted agent is in one sentence."}'
```

The request returns `202 Accepted`. Read authoritative control state:

```bash
curl \
  http://localhost:5000/hpd/sessions/{sessionId}/threads/{threadId}/state
```

Open the committed event stream for transcript and live output:

```bash
curl -N \
  "http://localhost:5000/hpd/sessions/{sessionId}/threads/{threadId}/events?after=1:0"
```

You have now exercised the hosted path end to end. The deeper [Hosted Streaming API](../guides/hosting/hosted-streaming-api.md) explains cursor recovery, steering, interruption, and middleware responses.

## What Happens

`AddHPDAgentRuntime(...)` registers a named hosted runtime and installs the immutable provider
composition generated from the provider packages referenced by this application. A hosted service
runs the recipe and calls `BuildAsync()` on the runtime when the app starts, and disposes the runtime
when the app stops. `BuildAsync()` validates each code agent against that composition, so a definition that names a
provider the application does not reference stops the app at startup. The agent itself is built
the first time it runs.

`AddAgent("assistant", definition)` registers the `AgentConfig` as a code agent with the id
`assistant`. As the only code agent, it is the default agent. The registration name,
`getting-started`, selects the runtime in `MapHPDAgent(...)` and is not an agent id. A code agent is
read-only over HTTP and never written to the agent store. `WithOpenAI(...)`
selects its chat provider; agent settings belong on the definition.

The recipe is applied once to build the runtime. `WithFileSessionStore(...)` creates a segmented `FileSessionStore` for hosted sessions
and canonical thread journals, with a file-backed content store beside it.
`WithAgentStore(...)` stores agent definitions created over HTTP; this sample uses
`JsonAgentStore`. Without these calls the runtime uses in-memory stores.

`MapHPDAgent(...)` maps the built-in HPD Agent endpoints under `/hpd`.

An input's `agentId` selects the default agent or a stored definition on the same runtime; an input
without one runs the default agent. `GET /hpd/agents` lists both, each with its `source` (`Code` or
`Stored`). Unknown agent ids return `404` and are never synthesized.

When a hosted input request arrives, hosting resolves the agent the input names, reserves thread-run ownership, commits the start fact, and queues the input into that runtime. The backend owns committed events, middleware responses, client tools, permissions, and interruptions. Hosted clients read control state from `/state` and use one `/events?after={appliedCursor}` SSE stream for catch-up and future commits. For the runtime and the agents it runs, see [The Runtime And Its Agents](../concepts/runtime-and-agents.md).

## Next

At this point, the first path is complete: define an agent, run and stream it, add a tool, keep session history, save state, and host the runtime.

Choose a next track:

| Track | Start Here |
| --- | --- |
| Build a web client | [Hosted Streaming API](../guides/hosting/hosted-streaming-api.md) and [TypeScript Client Events](../guides/events/typescript-client.md) |
| Host multiple agents | [Hosted Runtimes And Agents](../concepts/hosted-runtimes-and-agents.md) and [Stored Agent Definitions](../guides/hosting/stored-agent-definitions.md) |
| Expose a workflow over HTTP | [Hosting Workflows](../guides/hosting/workflows-aspnet.md) |
| Add real tool surfaces | [Author A Tool Harness](../guides/tools/author-a-tool-harness.md), [MCP Servers](../guides/tools/mcp-servers.md), and [OpenAPI Tools](../guides/tools/openapi-tools.md) |
| Publish a contract or client | [ASP.NET OpenAPI Contracts](../guides/hosting/openapi-contract.md) |
| Add safety and control | [Middleware Overview](../guides/middleware/overview.md) and [Permissions Middleware](../guides/middleware/permissions.md) |
| Add orchestration | [Subagents](../guides/agents/subagents.md) and [Workflows](../guides/workflows/overview.md) |
| Ship the runtime | [ASP.NET Core Hosting](../guides/hosting/aspnet-core.md), [Stored Agent Definitions](../guides/hosting/stored-agent-definitions.md), and [Logging And Telemetry](../guides/observability/logging-and-telemetry.md) |

For a short orchestration tutorial, continue to [Build A Workflow](agent-workflow.md).
