# Event subscription

This pre-1.0 change gives `Agent` one way to observe events. It is breaking; there are no aliases.

## One verb, push or pull

`Subscribe` pushes events to a handler when you pass one, and returns a bounded inbox when you don't:

```csharp
// push
using var text = agent.Subscribe<TextDeltaEvent>(evt => Console.Write(evt.Text));

// pull
await using var events = agent.Subscribe<AgentEvent>(new ThreadKey(sessionId, "main"));
await foreach (var evt in events)
    await socket.SendAsync(evt);
```

- Both shapes take the same scope: all same-owner events, one exact thread, or a thread and an `AgentEventHierarchy`.
- The inbox is subscribed when `Subscribe` returns, so events emitted before the first read are kept within its policy.
- `EventInbox<T>` can be enumerated directly with `await foreach`.

## Removed and renamed

| Before | After |
| --- | --- |
| `agent.SubscribeAny(...)` (9 overloads) | `agent.Subscribe<AgentEvent>(...)` |
| `Subscribe` overloads taking `Func<T, Task>` | `Func<T, ValueTask>`: write `async e => ...` or `async ValueTask (e) => ...` |
| `agent.CreateEventInbox<T>(thread, ...)` | `agent.Subscribe<T>(thread, ...)` |
| No unscoped inbox | `agent.Subscribe<T>()` |
| `agent.ObserveStruct<T>(...)` | `agent.SubscribeStruct<T>(...)` |
| `agent.EventCoordinator`, `agent.StructEvents` (public) | Internal; use `Subscribe` and `SubscribeStruct` |

Middleware hook contexts keep their own event surfaces; this change affects only the `Agent` object.
