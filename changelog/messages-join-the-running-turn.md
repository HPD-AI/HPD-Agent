# Messages join the running turn

This pre-1.0 change removes the input queue. It is breaking; there are no aliases.

A user message sent while a turn runs now joins that turn, which reads it before its next model request. When nothing can take it, it starts a turn. A message is never refused because the thread is busy, and it never names an execution. When a turn is cancelled or fails before reading messages that joined it, the agent answers all of them in one follow-up turn.

```csharp
var run = agent.RunAsync(new UserMessagesInputEvent
{
    SessionId = sessionId,
    ThreadId = "main",
    Messages = [new ChatMessage(ChatRole.User, "Also check the tests")]
});
var result = await run; // AgentInputResult.Steered when it joined the running turn
```

Over HTTP the `/inputs` response is `started` or `steered`; both carry the execution that answers the message.

## Removed and changed

| Before | After |
| --- | --- |
| `UserMessagesInputEvent.Delivery` and `AgentInputDelivery` (`Queue`, `Steer`) | Removed. A message joins the running turn or starts one |
| Steering by sending a message with `Delivery = Steer` and the active `ThreadExecutionId` | Send the message; a message with a `ThreadExecutionId` returns `400 ThreadExecutionIdNotAllowed` over HTTP |
| `409 ThreadExecutionActive` for a message on a busy thread | `202` with `steered`, or `started` once the running work finishes. Other work still returns `409` |
| `AgentInputDisposition.Queued`, wire `"queued"` | `AgentInputDisposition.Started`, wire `"started"`; joined messages return `"steered"` |
| `POST .../queue/start`, `StartQueuedWorkAsync`, `QueuePromotion` on the cancel result | Removed. Messages left unread by a cancel run next on their own |
| C# client `SendMessageAsync`, `SteerTextAsync`, `delivery` parameters, `IsQueued` | `SendTextAsync` and `SendMessagesAsync` with no delivery; `IsStarted` and `IsSteered` |
| TypeScript `execution.steer()`, `thread.executions.startQueuedWork()`, `SendResult` `busy` | Removed. `send()` returns `started` or `steered` |
| Headless UI `steer()` and the `busy` submission reason | Removed. `sendMessage` works while the agent runs |
| TUI follow-up queue, its preview, `Alt+Up` editing, and Escape to steer | In the sample app, Enter sends into the running turn and Esc cancels it. There is no queue, preview or editing of queued messages; the keys are the sample's, and an app chooses its own. |
| Studio `agent.input.steer` command | Removed. `agent.input.submit` is available while a turn runs |
