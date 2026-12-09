# Render An Event Stream

Use this guide when you are building a UI, TUI, bot adapter, dashboard, or hosted client that needs to turn HPD events into something people can read.

HPD sends events linearly. Your app chooses a projection:

- transcript: user messages, assistant text, reasoning, and final output
- timeline: model calls, tools, retries, and completion
- interaction queue: permission, continuation, clarification, and client-tool requests
- hierarchy: workflows, subagents, tool calls, and nested agent activity
- debug log: raw event arrival order

## Subscribe Locally

For in-process agents, subscribe on the `AgentRuntime` before `RunAsync(...)`. A runtime subscription observes the runs of every agent the runtime runs:

```csharp
using var events = runtime.Subscribe<AgentEvent>(evt =>
{
    Render(evt);
});

var result = await runtime.RunAsync("Review this answer.");
```

Use typed subscriptions when one event family is all you need:

```csharp
using var text = runtime.Subscribe<TextDeltaEvent>(evt =>
{
    transcript.Append(evt.MessageId, evt.Text);
});
```

## Route Events By Family

Start with a small routing table. Add product-specific rendering after the basics work.

| Event family | Render as |
| --- | --- |
| `TextMessageStartEvent`, `TextDeltaEvent`, `TextMessageEndEvent` | Assistant message block |
| `ReasoningMessageStartEvent`, `ReasoningDeltaEvent`, `ReasoningMessageEndEvent` | Collapsible reasoning block |
| `ToolCallStartEvent`, `ToolCallArgsEvent`, `ToolCallResultEvent`, `ToolCallEndEvent` | Tool activity under the current message or agent |
| `PermissionRequestEvent`, `PermissionResponseEvent`, `PermissionResolvedEvent` | Blocking prompt and terminal decision attached to a tool/function |
| `Workflow*` | Workflow timeline, layer, node, or route |
| Retry, middleware, schema, and diagnostic events | Debug or observability lane |
| Thread events | History and replay projection |

## Build A Minimal Projection

One simple projection model is a node with a stable id, a kind, a label, and the events attached to it:

```csharp
public sealed record EventNode(
    string Id,
    string Kind,
    string Label,
    int Depth,
    List<AgentEvent> Events);
```

Choose the parent key from the most specific field available:

```csharp
using HPD.Agent.Workflows;

static string ProjectionKey(AgentEvent evt) =>
    evt switch
    {
        PermissionRequestEvent e => $"permission:{e.PermissionId}",
        PermissionResponseEvent e => $"permission:{e.PermissionId}",
        PermissionResolvedEvent e => $"permission:{e.PermissionId}",
        ToolCallStartEvent e => $"tool:{e.CallId}",
        ToolCallArgsEvent e => $"tool:{e.CallId}",
        ToolCallResultEvent e => $"tool:{e.CallId}",
        ToolCallEndEvent e => $"tool:{e.CallId}",
        TextDeltaEvent e => $"message:{e.MessageId}",
        WorkflowAgentStartedEvent e => $"workflow:{e.WorkflowName}:agent:{e.AgentId}",
        AgentEvent e when e.Metadata is not null =>
            $"agent:{string.Join("/", e.Metadata.AgentChain)}",
        _ => evt.TraceId ?? evt.EventFlowId ?? "run"
    };
```

This is intentionally a starting point. A production UI may use separate indexes for messages, tools, workflow nodes, and interactive requests.

## Attach Child Events

When you render a hierarchy, prefer this order:

```text
session + thread
  event flow or trace
    agent/workflow
      message
        tool call
          interactive request
```

Examples:

- Attach text deltas to `message:{MessageId}`.
- Attach tool args, result, and end to `tool:{CallId}`.
- Attach permission request/response to `permission:{PermissionId}`, and show it near the matching `CallId`.
- Attach workflow node events to `workflow:{WorkflowName}:agent:{AgentId}`.
- Use `Metadata.AgentChain` to label child agent output when it is present.
- Use `TraceId`, `SpanId`, and `ParentSpanId` for trace views, but do not require every event to have span data.

## Replay, Then Follow Live

A client that opens on an existing conversation renders its history and then keeps up with new events. `runtime.Observe(scope)` does both as one stream: it replays every thread in scope from a cursor, then follows their live events, with no event twice and none missed.

```csharp
await using var observation = runtime.Observe(ThreadSetScope.Session(sessionId));

await foreach (var item in observation.ReadAsync(ThreadSetReadStart.After(savedCursor)))
{
    Render(item.Delivery);
    savedCursor = item.Cursor;   // store it to resume later
}
```

Pick the scope:

| Scope | Threads observed |
| --- | --- |
| `ThreadSetScope.Session(sessionId)` | Every thread of the session, including threads created while it is read: subagent threads, a workflow run's threads, forks. |
| `ThreadSetScope.Thread(thread)` | The thread and its descendants, found from the parents threads store. Pass `AgentEventHierarchy.ExactThread` for the thread alone. |

A `ThreadSetCursor` holds a journal position per thread. `item.Cursor` is the position after that event. `ReadAsync` starts from `ThreadSetReadStart.Beginning` (the default), `After(cursor)`, or `Live`: only events published after the observation was opened, with nothing replayed. `cursor.ToString()` gives a token to store and `ThreadSetCursor.Parse(token)` reads it back. `item.IsLive` is false while history is replayed. Each delivery's `Route` carries the origin thread, the path from the root to it, and the execution id, which places descendant events under the right child.

Events stay in order within each thread; threads are not interleaved in a promised order. A thread is read at most once per observation, so open a new observation to read again.

A message's text is read once. Live, it arrives as the chunks the model streamed; on replay, as one stored delta.

A slow reader never slows the agents. If a reader falls far enough behind the live events to fill its buffer, reading throws `ThreadSetObservationFellBehindException` once the buffered events have been read. Open a new observation and read it after the exception's `Cursor`; the missed events are replayed from the journal. A message that was streaming when the reader fell behind is replayed in full, so a renderer that showed part of it replaces that part.

```csharp
while (true)
{
    try
    {
        await using var observation = runtime.Observe(scope);
        await foreach (var item in observation.ReadAsync(ThreadSetReadStart.After(savedCursor)))
        {
            Render(item.Delivery);
            savedCursor = item.Cursor;
        }
        break;
    }
    catch (ThreadSetObservationFellBehindException behind)
    {
        savedCursor = behind.Cursor;
    }
}
```

`Subscribe` is for code that only reacts to events as they happen and needs no route or cursor: it pushes events to a handler, or fills a typed inbox, for all events, one thread, a thread hierarchy or a session. Anything that reads routed events, live or replayed, uses `Observe`. `runtime.GetPendingRequests(sessionId)` lists the requests waiting for an answer across a session's threads.

## Hosted Streams

Hosted SSE sends the same observation as described in [Hosted Streaming API](../hosting/hosted-streaming-api.md). Each event's SSE `id` is the cursor after it. Resume with `after={id}` or the standard `Last-Event-ID` header. The projection rules are the same once the client has parsed each event.

Use HTTP command routes to submit input or respond to bidirectional events such as permissions. Keep commands separate from observation so reconnecting the SSE stream cannot duplicate them.

Do not mix the transport APIs: direct in-process code subscribes with `runtime.Subscribe...` and calls `runtime.RunAsync(...)`; ASP.NET Core hosted clients restore controls from `/state`, observe SSE after their applied cursor, and submit input to hosted routes.

## Canonical Boundaries

Thread-scoped projectable events commit before publication. Replay and live delivery use the same event types and handlers. Process-local diagnostics and struct events are separate surfaces rather than events that silently disappear during recovery.

For full replay, consume bounded canonical batches from position zero and retain semantic projection state rather than raw event objects. For live UI, continue from the last successfully applied thread position.

## Compacted Thread Views

Render durable thread projection, not raw event count.

When thread history contains `THREAD_HISTORY_COMPACTION_CHECKPOINT`, apply its semantic result. The checkpoint is appended after the source events, which stay in the journal, so a transcript may retain, collapse, or hide the compacted range. An event-log or audit view can show the checkpoint, compacted ids, summary text, and timestamp.

Live `CompactionEvent` belongs in a diagnostic lane. It is not the durable thread-history projection instruction.

## Related Pages

- [Event Streams And Hierarchies](../../concepts/event-streams-and-hierarchies.md)
- [Tool And Function Events](../events/tool-and-function-events.md)
- [Bidirectional Events](../events/bidirectional-events.md)
- [Lifecycle, Retry, And Error Events](../events/lifecycle-retry-and-error-events.md)
- [Thread History And Forking](thread-history-and-forking.md)
- [Compaction](compaction.md)
- [Run A Workflow](../workflows/running.md)
- [Channel Output And Requests](../channels/output-and-requests.md): a platform conversation's events as turns, text and requests
- [Events Reference](../../reference/events.md)
