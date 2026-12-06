# Session observation, turn inputs and SayAsync

This pre-1.0 change lets one observation follow a whole conversation across its threads, records which inputs each turn answers and who sent them, and adds messages without a model call. It is breaking; there are no aliases.

## Observe a conversation

`runtime.Observe(scope)` replays every thread in scope from a cursor, then follows their live events, with no event twice and none missed:

```csharp
await using var observation = runtime.Observe(ThreadSetScope.Session(sessionId));
await foreach (var item in observation.ReadAsync(ThreadSetReadStart.After(savedCursor)))
{
    Render(item.Delivery);
    savedCursor = item.Cursor;
}
```

`ThreadSetScope.Session(sessionId)` covers every thread of the session, including threads created while it is read. `ThreadSetScope.Thread(thread)` covers a thread and its descendants. A `ThreadSetCursor` holds a position per thread; `ToString()` and `Parse` store and restore it.

`ReadAsync` starts from `ThreadSetReadStart.Beginning` (the default), `After(cursor)` or `Live` (only events published after the observation was opened). `Observe` is the one routed reader: the routed `Subscribe` overloads that returned a `DeliveryInbox<AgentEventDelivery>` are removed. `Subscribe` stays for handlers and typed inboxes, live only, and gains a session scope: `runtime.Subscribe(sessionId, handler)`. `runtime.GetPendingRequests(sessionId)` lists a session's waiting requests.

A message's text is read once: live as streamed chunks, on replay as one stored delta. A reader that falls behind ends its own observation with `ThreadSetObservationFellBehindException` instead of slowing every agent; open a new observation after its `Cursor`. Hosted SSE closes such a client's stream, and the client reconnects from its last id. In HPD-Events, `EventInboxOptions.FaultWhenFull` ends a full inbox with `EventInboxOverflowException` instead of making the publisher wait.

Hosted `/events?hierarchy=ThreadAndDescendants` now replays descendant threads instead of showing only their live events. Its SSE `id` is the cursor after each event: the sequence number while only the anchor has a position, so `ExactThread` streams are unchanged, and otherwise an opaque token. Clients send it back unchanged and compare each event with the position of its own thread, `route.origin`.

## Threads under a parent

`CreateThreadAsync(..., parent: thread)` stores the parent with the new thread, as subagent threads already did. Observers see the thread beneath it, live and after a restart. Workflows put a run's thread beneath the thread that started it, and node threads beneath the run's thread.

## Which inputs a turn answers

`THREAD_EXECUTION_STARTED` carries `Inputs`: one `AgentTurnInput(ClientInputId, AuthorId, AuthorName)` per input the turn answers. A follow-up turn of joined messages lists every one of them. A user message's author ID is set with `message.WithAuthorId(id)` and stored with the message.

## Say something without a model call

```csharp
await runtime.SayAsync(new ThreadKey(sessionId, "main"), "Welcome back!");
```

It writes an assistant message, waits behind a running turn, runs input hooks only, and makes no model call. Inside an execution, `SayAsync` on the hook, function or input context adds the text to that execution's output, before the model reply that follows; it is committed even when an input hook then cancels the input.

## Removed and changed

| Before | After |
| --- | --- |
| `AgentRuntimeFeatureContext.LinkThread(child, parent)` | `CreateThreadAsync(..., parent: parent)` |
| A workflow's run thread sat beneath its starting thread live but at the top after a restart | Both places agree |
| `IAgentStreamingService.ObserveThreadEventsAsync` returned `ThreadEventObservationLease` | It returns `ThreadSetObservation` |
| `/events?hierarchy=ThreadAndDescendants` showed descendant threads live only | It replays them too |
| SSE `id` was always the anchor's sequence number | The cursor after the event; an opaque token once descendants have positions |
| C# client `HpdAgentSseAppliedCursor.SequenceNumber` | `Value` (string); `HpdAgentSseState` keeps a position per thread |
| TypeScript `HpdSseAppliedCursor { sequence }` | `{ value: string }` |
| Go `HpdSseAppliedCursor{Sequence}`, Python `HpdSseAppliedCursor(sequence)` | `{Value}`, `(value)` |
| TUI `AgentTuiBatch.FirstCursor`, `LastCursor`; `IHpdAgentTuiRuntime.ObserveAsync(after: long)` | `AgentTuiBatch.Cursor` and `ObserveAsync(after: ThreadSetCursor)` |
| A follow-up turn of joined messages kept only the first message's `ClientInputId` | It reports every input on `THREAD_EXECUTION_STARTED.Inputs`, and each message keeps its own |
| A journaled user text message lost its `AuthorName` on replay | `USER_MESSAGE` stores `authorName` and `authorId` |
| — | `AgentTurnInput`, `ThreadExecutionStartedEvent.Inputs`, `WithAuthorId`/`GetAuthorId`, TypeScript `SendOptions.clientInputId` |
| — | `AgentRuntime.SayAsync`; `SayAsync` on `HookContext`, `FunctionExecutionContext`, `BeforeInputContext`, `AfterInputContext` |
| A live observer received each streamed message's text twice | Once |
| A full observation inbox made every publisher wait, stalling all agents | The observation ends with `ThreadSetObservationFellBehindException`; SSE closes the stream |
| `runtime.Subscribe(anchor, hierarchy, options)` and `runtime.Subscribe(sessionId, options)` returning `DeliveryInbox<AgentEventDelivery>` | `runtime.Observe(ThreadSetScope.Thread(anchor, hierarchy))` or `Observe(ThreadSetScope.Session(sessionId))`, read with `ThreadSetReadStart.Live` |
| `ThreadSetObservation.ReadAsync(ThreadSetCursor? after)` | `ReadAsync(ThreadSetReadStart? from)`: `Beginning`, `After(cursor)`, `Live` |
| — | `ThreadSetObservationFellBehindException`; HPD-Events `EventInboxOptions.FaultWhenFull`, `EventSubscriptionOptions.FaultWhenFull`, `EventInboxOverflowException` |
