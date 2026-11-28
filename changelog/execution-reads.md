# Execution reads in the runtime

This pre-1.0 change moves reading a thread's executions from `HPD-Agent.Hosting` into `agent.Executions`, so any host can list, read, and wait for executions. It is breaking; there are no aliases.

```csharp
var thread = new ThreadKey(sessionId, "main");
var executions = await agent.Executions.ListAsync(thread);

await agent.RunAsync(new CancelInputEvent { SessionId = sessionId, ThreadId = "main", ThreadExecutionId = id });
var finished = await agent.Executions.WaitForFinishAsync(thread, id);
```

## Added

| API | Purpose |
| --- | --- |
| `agent.Executions.ListAsync(thread)` | Every execution of the thread, oldest first, whichever agent ran it; null when the thread does not exist |
| `agent.Executions.GetAsync(thread, threadExecutionId)` | One execution; null when the thread or execution does not exist |
| `agent.Executions.WaitForFinishAsync(thread, threadExecutionId)` | The execution once it has ended, by following committed events instead of polling |
| `ThreadExecution.IsTerminal` | True for every status but `active` |

## Removed and changed

| Before | After |
| --- | --- |
| `ThreadExecutionProjection` | `ThreadExecution` |
| `ThreadExecutionProjectionError` | `ThreadExecution.Error` is the `ThreadExecutionError` of the finish event |
| `ThreadExecutionProjector` was public | Internal; read executions through `agent.Executions` |
| Hosted cancel polled the execution every 10 ms | It waits with `WaitForFinishAsync` |
| Hosted cancel returned `409 ThreadExecutionCancellationRace` when the execution finished first | It returns `409 ThreadExecutionOwnershipMismatch` for any execution that no longer owns the thread |
