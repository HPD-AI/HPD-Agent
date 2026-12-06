# Run admission

This pre-1.0 change replaces `AgentRunStart` with `AgentAdmission` and gives runs four busy behaviours. It is breaking; there are no aliases.

A busy thread no longer fails a second agent's input with `thread_execution_busy`. Every agent on a session store shares one line per thread: the second agent's input waits and runs after the first, in arrival order. What a run does when its thread is busy is `AgentRunOptions.WhenBusy`:

| `WhenBusy` | When the thread is busy |
| --- | --- |
| `Join` (default) | A user message joins the running turn when that turn is the same agent's and still accepts input. Anything else waits, as `Queue`. |
| `Queue` | Waits for the thread, then runs as a turn of its own. |
| `Interrupt` | Cancels the running execution, whichever agent runs it, then runs. |
| `Reject` | Does not run. |

`run.Started` reports how the run was admitted:

```csharp
var run = runtime.RunAsync(input, new AgentRunOptions { WhenBusy = AgentBusyBehavior.Queue });
switch (await run.Started)
{
    case AgentAdmission.Started started: /* runs as started.ThreadExecutionId */ break;
    case AgentAdmission.Queued queued:   /* waits for queued.ActiveThreadExecutionId */ break;
    case AgentAdmission.Joined joined:   /* joined joined.ThreadExecutionId */ break;
}
```

Hosted `POST /inputs` answers `queued` with `activeThreadExecutionId` for work that waits, instead of `409 ThreadExecutionActive`, and the work runs after the active turn.

## Removed and changed

| Before | After |
| --- | --- |
| `AgentRunStart` | `AgentAdmission` |
| `AgentRunStart.Busy` | `AgentAdmission.Rejected` |
| `AgentRunStart.NoExecution` for a message that joined the running turn | `AgentAdmission.Joined` |
| — | `AgentAdmission.Queued`, `AgentAdmission.Interrupted` |
| `AgentInputResult.Steered` and `AgentInputResult.Rejected` | `AgentInputResult.NotRun`, carrying the run's `AgentAdmission` |
| `AgentBusyBehavior.Wait` (default) | `Join` (default) or `Queue` |
| A second agent's input on a busy thread failed with `thread_execution_busy` | It waits for the thread |
| Hosted `/inputs`: other work on a busy thread answered `409 ThreadExecutionActive` | It answers `queued` |
| — | `AgentInputDisposition.Queued`; the TypeScript client's `send` returns `{ status: 'queued', activeExecutionId }` |
