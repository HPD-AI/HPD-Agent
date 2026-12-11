# Event Streams And Hierarchies

HPD Agent emits events as a stream. A console can print that stream in arrival order, a chat UI can project it into messages, a TUI can project it into panels, and an orchestration view can project it into a tree of workflows, agents, tools, and middleware prompts.

The important model is:

```text
event stream: ordered runtime events
event projection: the view your app builds from those events
hierarchy: one useful projection, built from correlation fields
```

Do not assume every event is born as a perfect tree node. Some events carry full span data, some carry message or tool ids, and some carry agent metadata. Use the fields that match the view you are building.

## Flat Stream, Structured View

A live stream might arrive like this:

```text
WorkflowStartedEvent
WorkflowAgentStartedEvent
MessageTurnStartedEvent
TextMessageStartEvent
TextDeltaEvent
ToolCallStartEvent
PermissionRequestEvent
PermissionResponseEvent
PermissionResolvedEvent
ToolCallResultEvent
ToolCallEndEvent
TextMessageEndEvent
WorkflowAgentCompletedEvent
WorkflowCompletedEvent
```

A UI can project the same stream like this:

```text
DraftAndReview workflow
  Drafter node
    message turn
      assistant message
      tool call
        permission request
        result
  workflow complete
```

That projection is a client responsibility. HPD gives you the event families and correlation fields; your app decides whether to render a transcript, timeline, trace tree, approval queue, or debug log.

## Ids You'll Meet

Events and runtime APIs carry many ids. Most code needs only a few of them.

| Group | Ids | Use them for |
| --- | --- | --- |
| Everyday | `SessionId`, `ThreadId`, `MessageId`, `CallId`, `RequestId` | Addressing a conversation and its threads, grouping a message's output, following a tool call, answering a request. A `ThreadHandle` carries the first two for you as its `Key`. |
| UI and host | `ThreadExecutionId`, `ClientInputId`, the stream cursor (`ThreadSequenceNumber`, `after=` on hosted event routes), `MessageTurnId` | Cancelling or waiting for one execution, making a resend safe, resuming a stream without gaps, grouping a turn's events. |
| Diagnostic | Everything else, such as `TraceId`, `SpanId`, `ParentSpanId`, and invocation and fork ids | Traces, logs, and debugging views. Read them when a tool asks for them; ordinary rendering and routing do not need them. |

## Correlation Fields

Use these fields to build projections:

| Field | Use it for |
| --- | --- |
| `SessionId` and `ThreadId` | Durable runtime scope and thread history lookup |
| `MessageTurnId` | The message turn that produced a content or turn event |
| `TraceId` | Live execution trace for a message turn |
| `SpanId` and `ParentSpanId` | Span-style parent/child relationships when present |
| `Metadata.AgentChain` | Agent/workflow ancestry labels |
| `Metadata.Depth` | Nesting depth for agent-attributed events |
| `MessageId` | Text, reasoning, and tool activity under one assistant message |
| `CallId` | Tool-call lifecycle grouping |
| `RequestId` | Permission, question and client-tool request/response grouping |
| `WorkflowName`, `AgentId`, `LayerIndex`, `FromNodeId`, `ToNodeId` | Workflow timeline and graph rendering |

`TraceId`, `SpanId`, and `ParentSpanId` are strongest for turn, iteration, and tool-start hierarchy. Not every event has a span. Tool args, result, and end events should usually be grouped with their `CallId`. `MessageTurnId` groups content by turn, but it is not the same thing as span hierarchy.

## Common Projections

| Projection | Primary fields |
| --- | --- |
| Chat transcript | `MessageId`, text/reasoning start/delta/end events |
| Tool activity | `CallId`, `ToolHarnessName`, `CallType`, `Name` |
| Permission queue | `RequestId`, `CallId`, `FunctionName`, interactive channel |
| Workflow timeline | `WorkflowName`, workflow node ids, layer events, edge events |
| Agent tree | `Metadata.AgentChain`, `Metadata.Depth`, `Metadata.ParentAgentId` |
| Trace view | `TraceId`, `SpanId`, `ParentSpanId` |
| Thread replay | `SessionId`, `ThreadId`, `MessageTurnId`, thread event sequence |

For most product UIs, start with transcript and tool activity. Add workflow and agent projections only when the app actually exposes workflows, subagents, or workflow capabilities.

## Workflows And Subagents

Subagents and workflow capabilities are still tools from the parent agent's point of view. Their parent run can emit normal tool events with `CallType` set to `SubAgent` or `Workflow`. The child execution can also emit its own events into the parent event path when the runtime links the child coordinator to the parent coordinator.

Workflows add dedicated workflow events such as:

- `WorkflowStartedEvent`
- `WorkflowCompletedEvent`
- `WorkflowAgentStartedEvent`
- `WorkflowAgentCompletedEvent`
- `WorkflowAgentSkippedEvent`
- `WorkflowEdgeTraversedEvent`
- `WorkflowLayerStartedEvent`
- `WorkflowLayerCompletedEvent`
- `WorkflowDiagnosticEvent`

Generated workflow and subagent wrappers forward parent context for event coordination. Keep exact model-mediated permission and child-event assertions in your own integration tests until your app validates the full flow it depends on.

## Canonical Scope

Thread-scoped projectable events are canonical facts. They commit before publication and retain the same event identity, payload, and `ThreadSequenceNumber` during catch-up and live delivery. Process-local activity uses diagnostics, struct events, or stateless publication according to its purpose.

Subagent journal ownership follows its conversation policy. A child may use the parent session, a fresh thread, a forked thread, an existing thread, or a new session. Project each journal according to the policy selected by the application.

## Rendering Rule

Prefer this order when building a nested view:

```text
session + thread
  event flow or trace
    agent/workflow metadata
      message
        tool call
          interactive request
```

When a field is missing, fall back to the nearest useful parent. For example, a `ToolCallResultEvent` may not have span data, but it has `CallId`, so attach it to the matching `ToolCallStartEvent`.

## Related Pages

- [Streaming Events](../getting-started/streaming-events.md)
- [Render An Event Stream](../guides/sessions-and-streaming/render-an-event-stream.md)
- [Run A Workflow](../guides/workflows/running.md)
- [Events Reference](../reference/events.md)
