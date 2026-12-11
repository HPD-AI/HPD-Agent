# Events Overview

Events are the runtime language of HPD Agent. They are how local apps, hosted clients, TUIs, bot adapters, middleware, sessions, workflows, and subagents observe what is happening during a run.

The simplest event experience is streaming text. The broader event model lets you build:

- transcripts from text and reasoning events
- tool timelines from tool-call events
- permission prompts from bidirectional interactive events
- workflow timelines from workflow events
- subagent and workflow views from metadata and child events
- trace views from trace/span fields
- thread replay from durable thread events

## What To Read

Start here:

- [Streaming Events](../../getting-started/streaming-events.md): first local subscription.
- [Application Composition](application-composition.md): how generated event
  schemas are selected, persisted, and kept AOT-safe.
- [Event Streams And Hierarchies](../../concepts/event-streams-and-hierarchies.md): the mental model for flat streams and nested projections.
- [Render An Event Stream](../sessions-and-streaming/render-an-event-stream.md): practical rendering guidance for UIs and clients.
- [Tool And Function Events](tool-and-function-events.md): render tool calls and emit progress from tool code.
- [Bidirectional Events](bidirectional-events.md): request/response event flows for permissions, clarification, and host decisions.
- [TypeScript Client Events](typescript-client.md): consume live streams, thread history, custom events, and interactive requests from TypeScript apps.
- [Custom Events](custom-events.md): define app-specific events, emit them from
  middleware, and encode them through the selected application composition.
- [Serialization And Registration](serialization-and-registration.md): event envelopes, custom discriminators, and AOT metadata.
- [Canonical And Process-Local Events](canonical-and-process-local-events.md): choose between replayable thread facts and process-local activity.
- [Lifecycle, Retry, And Error Events](lifecycle-retry-and-error-events.md): turn lifecycle, retries, and failure rendering.
- [Testing Event-Driven Code](testing-event-driven-code.md): capture and assert event-driven behavior.
- [Logging And Telemetry](../observability/logging-and-telemetry.md): export agent events and usage into logs and metrics.

Then use focused pages:

- [Run A Workflow](../workflows/running.md): render workflow progress, nodes, and routes.
- [Permissions Middleware](../middleware/permissions.md): answer bidirectional permission events.
- [Hosted Streaming API](../hosting/hosted-streaming-api.md): read control state and receive committed events over resumable SSE.
- [Thread History And Forking](../sessions-and-streaming/thread-history-and-forking.md): read durable thread event history.
- [Events Reference](../../reference/events.md): event families, envelopes, and publication semantics.

## Core Rule

HPD sends events linearly. Your app projects them into the shape it needs.

```text
ordered event stream
  -> transcript
  -> tool timeline
  -> permission queue
  -> workflow tree
  -> subagent view
  -> trace/debug log
```

## Event Families

Most events belong to a family, an abstract `AgentEvent` base for one kind of
activity. In .NET you can subscribe to every event, one family, or one event:

```csharp
agent.Subscribe<AgentEvent>(evt => Log(evt));
agent.Subscribe<AgentToolEvent>(evt => ShowToolActivity(evt));
agent.Subscribe<ToolCallResultEvent>(evt => Show(evt.Result));
```

A family changes only what a subscription receives. Each event keeps its own
discriminator, payload, and durability. A family subscriber also receives
members added later.

| Area | Families |
|---|---|
| Conversation | `AgentTextEvent`, `AgentReasoningEvent`, `AgentTranscriptEvent`, `AgentTurnEvent`, `AgentThreadEvent` |
| Tools and requests | `AgentToolEvent`, `AgentClientToolEvent`, `AgentPermissionEvent`, `AgentQuestionEvent`, `AgentCommandEvent`, `AgentFileEvent` |
| Agent features | `AgentCapabilityEvent`, `AgentSkillEvent`, `AgentSubAgentEvent`, `AgentGoalEvent`, `AgentOperationEvent`, `AgentWorkflowEvent`, `AgentStructuredOutputEvent`, `AgentContentEvent` |
| Voice (`HPD-Agent.Voice`) | `AgentSpeechOutputEvent`, `AgentCallEvent` |
| Coding | `AgentDebugSessionEvent`, `AgentDebugStateEvent`, `AgentDebugProgressEvent`, `AgentLanguageServerEvent` |
| Health and measurement | `AgentProviderEvent`, `AgentResilienceEvent`, `AgentDiagnosticEvent`, `AgentEvaluationEvent`, `AgentTuiPerformanceEvent` |

Some events have no family and are subscribed to by their own type, such as
`PlanUpdatedEvent` and `PIIDetectedEvent`. To follow all debugger activity,
subscribe to `AgentEvent` and match `IDebugEvent`.

The [event family reference](../../reference/event-families.md) lists every
first-party family and its events.

### Your Own Family

Name the family on an abstract class that derives from `AgentEvent`:

```csharp
[EventFamily("acme.billing")]
public abstract record BillingEvent : AgentEvent;

public sealed record InvoiceCreatedEvent(string InvoiceId) : BillingEvent;
```

The name identifies the family outside .NET, so keep it when you rename the
class. An event derives from `AgentEvent` or directly from a family; the build
reports `HPDAEVT008` otherwise.

### Generated Clients

A client generated from your host knows the same families by name, such as
`tool` or `acme.billing`:

| Language | Use |
|---|---|
| TypeScript | `families: { tool: handler }` on `observe`, and `EventOfFamily<'tool'>` |
| Python | `is_in_family(event, "tool")` and `EVENT_FAMILIES` |
| Go | a `ToolFamilyEvent` interface in a type switch |
| C# | `event is IToolFamilyEvent` |

In TypeScript, an event with its own handler also reaches its family handler.

## Push Or Pull

Observation has one verb, `Subscribe`, on the `AgentRuntime`. Pass a handler and the runtime calls
it for each event; omit the handler and you get a bounded inbox you read yourself. A subscription
sees the events of every agent the runtime runs:

```csharp
// push: react in-process (print, log, prompt)
using var text = runtime.Subscribe<TextDeltaEvent>(evt => Console.Write(evt.Text));

// pull: forward at your own pace (SSE, WebSocket, a bot)
await using var events = runtime.Subscribe<AgentEvent>(
    chat.Key,
    AgentEventHierarchy.ThreadAndDescendants);
await foreach (var evt in events)
    await socket.SendAsync(evt);
```

Both shapes take the same scope: all of the runtime's own events, one exact thread, or a thread hierarchy.
A `ThreadHandle` such as `chat` has the push shape already scoped to its thread:
`chat.Subscribe<TextDeltaEvent>(...)` sees only that thread's events, and
`chat.Subscribe<TEvent>(AgentEventHierarchy.ThreadAndDescendants, handler)` adds the threads beneath it.
The inbox is subscribed when `Subscribe` returns, so nothing emitted before your first read is
lost. Its policy decides what happens when you fall behind: `EventInboxOptions.Deterministic()`
(the default shape) makes the agent wait, `LatestOnly()` keeps only the newest event, and
`LossyTelemetry()` drops new events. Always dispose an inbox you stop reading. Disposing either
shape stops observation only; it never cancels the run. Process-local struct events use
`SubscribeStruct<TEvent>(...)`.

For hierarchy, use the most specific correlation fields available: `MessageId` for message content, `CallId` for tools, `RequestId` for bidirectional flows, workflow node ids for workflows, agent metadata for child-agent labels, and trace/span fields for trace views.

Durable thread-scoped projectable events commit to the canonical journal before publication.
Live-only diagnostics, progress, metrics, and high-volume samples use their dedicated runtime
surfaces. Choose `[DurableEvent]` only when the event must participate in replay and thread
reconstruction.
