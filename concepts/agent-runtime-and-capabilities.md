# Agent Runtime And Capabilities

This page is the map of the HPD Agent runtime. Use it when you know the first agent path and want to understand where the larger pieces fit.

The short version:

```text
AgentBuilder configures the runtime.
Agent runs message turns.
Providers supply clients.
Tools and middleware shape what can happen during the turn.
Events describe what happened.
Sessions and threads decide where state lives.
Hosting exposes the same runtime over a process boundary.
```

## Runtime Loop

A normal message turn follows this shape:

```text
user input
  -> message-turn middleware
  -> thread history and run context
  -> model iteration
      -> provider chat client
      -> optional tool/function calls
      -> function middleware and permissions
      -> tool results
      -> more iterations if needed
  -> assistant result
  -> events, thread projection, persistence, eval/telemetry hooks
```

`RunAsync(...)` performs the turn and returns an `AgentTurnResult`. During the same turn, the agent publishes events for text, tool calls, permissions, retries, errors, middleware, nested agents, workflows, audio, evaluation, and diagnostics.

## The Runtime Lifetime

The agent's runtime lives as long as the `Agent` object. `BuildAsync()` starts it and disposing the agent stops it:

```csharp
await using var agent = await new AgentBuilder()
    .WithOpenAI("gpt-6.2")
    .BuildAsync();          // runtime started

await agent.RunAsync("Summarize the open issues.");
                            // leaving the scope disposes the agent and stops the runtime
```

Starting the runtime creates its input loop, event coordinator, struct-event hub, input queue, cancellation lifetime, runtime capabilities, and operation registry, then runs the start middleware hooks. `RunAsync(...)` queues its input into that loop and returns the completed `AgentTurnResult` when the turn finishes. Because the runtime is always running, the agent is addressable for its whole lifetime: hosted HTTP/SSE clients, bot adapters, TUI runtimes, externally executed client tools, middleware response routing, background subagents, and other runtime-owned work all reach the same loop.

The start/stop middleware hooks run once per runtime:

- `BeforeStartAsync` and `AfterStartedAsync` run during `BuildAsync()`.
- `BeforeStopAsync` and `AfterStoppedAsync` run during disposal.
- Message-turn, iteration, function, and thread hooks run inside each turn the runtime processes.

A run without a session starts an ordinary session with its main thread. `AgentTurnResult.SessionId` and `ThreadId` identify it, so the conversation can be continued:

```csharp
var first = await agent.RunAsync("Draft a release note.");
await agent.RunAsync("Make it shorter.", sessionId: first.SessionId);
```

## One Runtime, Many Agents

The runtime runs more than the agent the builder described. It knows three kinds of definition:

| Source | Examples | Editable |
| --- | --- | --- |
| Default | The agent the builder described | No |
| Code | Harness subagents declared with `FromConfig` or `FromParent` | No |
| Stored | Definitions in the agent store, created with `agent.Definitions.CreateAsync(...)`, Studio, or HTTP | Yes |

Any of them can answer a turn. Agents are independent of sessions and threads, so a thread keeps one history whichever agent answers:

```csharp
var first = await agent.RunAsync("Fix the failing test.");
await agent.RunAsync("Review that change.", sessionId: first.SessionId, agentId: "reviewer");
```

Each execution records the agent that ran it (`ThreadExecutionStartedEvent.AgentId`). The runtime builds every other agent from its own definition plus the runtime's shared parts:

- **The definition** supplies instructions, model, harnesses, definition middleware, plan mode, and goals.
- **The runtime** supplies stores, providers and secrets, host services, events, the execution owner, and every middleware registered on the builder, including permissions and the sandbox.

Builder middleware is one instance shared by every agent, started and stopped once with the runtime. It reads per-agent facts from the hook context. Built agents are cached, reused across sessions and threads, and disposed with the runtime; their events reach `agent.Subscribe(...)` on the agent you built. Updating a stored definition through `agent.Definitions` takes effect on the next run, while a run already in progress finishes on the agent it started with.

## Capability Map

| Capability | Use It For | Start Here |
| --- | --- | --- |
| Providers and clients | Choosing model, audio, embedding, hosted-file, realtime, and other clients | [Providers, Clients, And Secrets](providers-clients-and-secrets.md) |
| Tools | Letting the model call C# functions | [Tools, Functions, And Harnesses](tools-functions-and-harnesses.md) |
| Tool harnesses | Grouping related generated functions and capability metadata | [Author A Tool Harness](../guides/tools/author-a-tool-harness.md) |
| Collapsed tools | Reducing model-facing tool overload with expandable containers | [Collapsing And Containers](../guides/tools/collapsing-and-containers.md) |
| Client tools | Letting a UI, editor, app, or remote client execute a tool | [Externally Executed Client Tools](../guides/tools/externally-executed-client-tools.md) |
| Events | Rendering live output, timelines, traces, approvals, and diagnostics | [Event Streams And Hierarchies](event-streams-and-hierarchies.md) |
| Sessions and threads | Durable conversation state, forks, replay, and thread-specific state | [Sessions, Threads, And Events](sessions-threads-and-events.md) |
| Middleware | Cross-cutting runtime behavior around turns, iterations, tools, and threads | [Middleware Lifecycle](middleware-lifecycle.md) |
| Permissions | Interactive gates for tool/function execution and app-specific policy | [Permissions Middleware](../guides/middleware/permissions.md) |
| Content | Uploading bytes, preserving thread references, and resolving provider-facing content | [Content Upload And Resolution](../guides/content/content-upload-and-resolution.md) |
| Subagents | Exposing specialist agents as tools with their own runtime policy | [Subagents](../guides/agents/subagents.md) |
| Workflows | Explicit graph orchestration across agents and functions | [Multi-Agent Overview](../guides/multi-agent/overview.md) |
| Hosting | HTTP commands, authoritative state, and resumable SSE for external clients | [ASP.NET Core Hosting](../guides/hosting/aspnet-core.md) |
| Observability | Logging, OpenTelemetry, and usage tracking at agent and client layers | [Logging And Telemetry](../guides/observability/logging-and-telemetry.md) |
| Evaluations | Batch, live, judge, safety, red-team, and report workflows | [Evaluations Overview](../guides/evaluations/overview.md) |
| Sandboxing | Environment-backed process placement, workspace binding, and isolation for command-capable tools | [Sandboxing Overview](../guides/sandboxing/overview.md) |

## Run Inputs And Outputs

The simplest input is a string:

```csharp
var result = await agent.RunAsync("Summarize this in one sentence.");
Console.WriteLine(result.Text);
```

Use richer input events when the run needs multiple messages, binary content, explicit session/thread routing, or per-run configuration. `UserMessagesInputEvent` may also omit messages to resume an existing scoped thread with only run configuration; the thread must already have history.

`AgentTurnResult.Text` is the final concatenated assistant text. Do not treat it as the whole runtime record. Tool calls, permission prompts, retries, errors, reasoning, custom progress, audio artifacts, workflow node activity, and evaluation scores are event-stream concerns.

If the app needs a UI, trace, timeline, permission queue, or replay view, subscribe to events or use hosted streaming. See [Render An Event Stream](../guides/sessions-and-streaming/render-an-event-stream.md).

## Extension Points

HPD has several extension points. Choose the one closest to the behavior you need:

| Need | Extension Point |
| --- | --- |
| Add or swap the model/audio/realtime backend | Provider or explicit client registration |
| Add one model-callable operation | `[AIFunction]` tool |
| Add a group of related operations | Tool harness |
| Hide and reveal a large tool surface | Collapsed harness |
| Add retrieval, policy, retry, formatting, telemetry, or content handling around the turn | Middleware |
| Add memory or dynamic context before the model call | Middleware plus app-owned storage or content storage |
| Store private runtime policy or progress | Middleware state |
| Ask the user or host for a decision during a run | Bidirectional events |
| Delegate to a specialist from the parent model | Subagent capability |
| Make the process deterministic and graph-shaped | Workflow |
| Serve clients outside the process | ASP.NET Core hosting |

## Providers And Structured Output

Provider capabilities are not identical. Some providers expose response-format or JSON-schema options through provider config, and ONNX Runtime has HPD-owned structured tool calling that turns local model output into normal HPD function calls.

Treat structured output as a provider capability unless a higher-level HPD API is documented for your scenario. Check the provider page before promising typed JSON behavior in application code.

Start with:

- [ONNX Structured Tool Calling](../guides/providers/onnx-structured-tool-calling.md)
- [Provider Setup Overview](../guides/providers/overview.md)
- [Provider Families](../reference/provider-families.md)

## State Model

HPD separates state into scopes:

| Scope | What Belongs There |
| --- | --- |
| Run | Per-call options, runtime middleware, temporary behavior |
| Thread | Conversation path, thread metadata, thread middleware state, thread event projection |
| Session | Session metadata, shared middleware state, thread tree, user/workspace grouping |
| Agent | Agent configuration, tools, clients, stores, middleware, hosted agent definition |
| Content | Uploaded or generated bytes and references, often scoped to a thread |

This is why thread-aware features such as compaction, audio projection, content upload, subagents, and permissions all need clear `sessionId + threadId` routing.

## Trust Boundaries

Treat these as untrusted unless your application has verified them:

- user input
- model output
- function arguments selected by the model
- tool results from external systems
- retrieved documents and web content
- uploaded files
- custom events from clients
- stored session or thread data loaded from a backend

System instructions, permission policy, storage authorization, tenant checks, network controls, and sandbox configuration belong to the host application. HPD gives you hooks, stores, events, permissions, and sandboxing surfaces; your app still owns the product policy.

Use:

- [Permissions Middleware](../guides/middleware/permissions.md) for interactive tool gates
- [Sandboxing Overview](../guides/sandboxing/overview.md) for process-execution boundaries
- [Content Upload And Resolution](../guides/content/content-upload-and-resolution.md) for user bytes and provider-facing content
- [Logging And Telemetry](../guides/observability/logging-and-telemetry.md) for sensitive-data choices
- [LLM Judges And Safety](../guides/evaluations/llm-judges-and-safety.md) and [Red Team](../guides/evaluations/red-team.md) for review signals

## What Not To Assume

Do not assume:

- every provider supports the same content, tool, response-format, or streaming features
- `AgentTurnResult.Text` includes everything important that happened
- function permission also controls every resource a tool body will access
- local file stores are production storage
- canonical delivery and replay preserve the same composed event value
- middleware `OnErrorAsync` observes every terminal non-cancellation failure but does not roll back side effects
- a hosted client can respond to an old permission request after the run has moved on

The runtime is powerful because these concerns are explicit. Keep the boundary visible in app code and docs.

## Related Pages

- [Agent Builder And Agent](agent-builder-and-agent.md)
- [Getting Started](../getting-started/index.md)
- [Events Overview](../guides/events/overview.md)
- [Middleware Overview](../guides/middleware/overview.md)
- [Custom Middleware](../guides/middleware/custom-middleware.md)
- [Multi-Agent Overview](../guides/multi-agent/overview.md)
- [Hosted Streaming API](../guides/hosting/hosted-streaming-api.md)
