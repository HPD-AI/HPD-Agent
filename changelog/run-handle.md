# Run handle

This pre-1.0 change makes `RunAsync(AgentInputEvent)` return an `AgentRun` instead of a `Task<AgentInputResult>`. It is breaking; there are no aliases.

Awaiting the run still gives the result, so `await agent.RunAsync(input)` is unchanged. The run also reports its start: `run.Started` completes as soon as the run owns its thread, with the execution id, before the work finishes. A run can ask to be refused instead of waiting on a busy thread:

```csharp
var run = agent.RunAsync(input, new AgentRunOptions { WhenBusy = AgentBusyBehavior.Reject });
if (await run.Started is AgentRunStart.Busy busy)
    return Conflict(busy.ActiveThreadExecutionId);
```

Hosted input submission and the in-process TUI admit work this way instead of reserving the thread themselves.

## Removed and changed

| Before | After |
| --- | --- |
| `Task<AgentInputResult> RunAsync(AgentInputEvent, CancellationToken)` | `AgentRun RunAsync(AgentInputEvent, CancellationToken)` and `RunAsync(AgentInputEvent, AgentRunOptions?, CancellationToken)` |
| Code that used the returned task directly (`WaitAsync`, `IsCompleted`, `Task.WhenAll`, a lambda returning it) | Use `run.Completion` |
| No way to learn the execution id before the run finished | `run.Started` reports `AgentRunStart.Started`, `Busy`, or `NoExecution` |
| A busy thread always made a run wait | `AgentRunOptions.WhenBusy`: `Wait` (default) or `Reject`, which gives `AgentInputResult.Rejected` |
