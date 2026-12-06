# Run admission

This pre-1.0 change replaces `AgentRunStart` with `AgentAdmission` and gives runs four busy behaviours. It is breaking; there are no aliases.

A busy thread no longer fails a second agent's input with `thread_execution_busy`. Every agent on a session store shares one line per thread: the second agent's input waits and runs after the first, in arrival order. What a run does when its thread is busy is `AgentRunOptions.WhenBusy`:

| `WhenBusy` | When the thread is busy |
| --- | --- |
| `Join` (default) | A user message joins the running turn when that turn is the same agent's and still accepts input. Anything else waits, as `Queue`. |
| `Queue` | Waits for the thread, then runs as a turn of its own. |
| `Interrupt` | Cancels the running execution, whichever agent runs it, then runs. |
| `Reject` | Does not run. |

A run that leaves `WhenBusy` unset uses the agent's `AgentConfig.WhenBusy` (default `Join`), which hosted `PATCH /agents/{agentId}` can also set as `whenBusy`.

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

Hosted `POST /inputs` answers with the same admission, tagged by `type`, and a control's `result`:

```json
{ "admission": { "type": "queued", "activeThreadExecutionId": "execution-123" } }
```

Work that waits is `queued` instead of `409 ThreadExecutionActive`, and runs after the active turn.

An input that repeats a `ClientInputId` the session already received does not run. It is admitted as `AgentAdmission.Duplicate` (hosted: `duplicate`). The session store keeps the receipts for `SessionStoreOptions.InputReceipts`: seven days and 10,000 per session unless configured.

A `CancelInputEvent` with a `ClientInputId` and a `SessionId` records its disposition, and a repeat answers with the first one.

## Removed and changed

| Before | After |
| --- | --- |
| `AgentRunStart` | `AgentAdmission` |
| `AgentRunStart.Busy` | `AgentAdmission.Rejected` |
| `AgentRunStart.NoExecution` for a message that joined the running turn | `AgentAdmission.Joined` |
| — | `AgentAdmission.Queued`, `AgentAdmission.Interrupted` |
| A repeated `ClientInputId` ran again | It is `AgentAdmission.Duplicate` and does not run |
| A repeated `CancelInputEvent` answered `NoActiveExecution` once the first had landed | With a `ClientInputId`, it answers with the first cancel's disposition |
| — | `ISessionStore.RecordInputReceiptAsync`; custom stores implement it and keep each receipt's `Result`. `SessionStoreOptions.InputReceipts` (`InputReceiptRetention`) |
| `AgentInputResult.Steered` and `AgentInputResult.Rejected` | `AgentInputResult.NotRun`, carrying the run's `AgentAdmission` |
| `AgentBusyBehavior.Wait` (default) | `Join` (default) or `Queue` |
| — | `AgentConfig.WhenBusy`, the agent's default; `AgentRunOptions.WhenBusy` is nullable and overrides it |
| A second agent's input on a busy thread failed with `thread_execution_busy` | It waits for the thread |
| — | Disposing the runtime takes waiting inputs out of the line: they end with `OperationCanceledException` and never start. Running turns still drain for `AgentConfig.Shutdown.GracefulDrainTimeout` |
| Hosted `/inputs`: other work on a busy thread answered `409 ThreadExecutionActive` | Its admission is `queued` |
| `InputSubmissionDto(Disposition, ThreadExecutionId, StartedAt, Result, ActiveThreadExecutionId)`; `disposition` was `started`, `steered`, or a control disposition | `InputSubmissionDto(Admission, Result)`; a control is admitted as `noExecution` and its `result` is a `control` result |
| `steered` | `joined` |
| `AgentInputDisposition` serialized as a number inside `result` | Serialized by name: `accepted`, `no_active_execution`, … |
| TypeScript `send` returned `{ status, execution }` | `{ admission, execution }`; `execution` is absent while the message is `queued` |
| C# client `HpdAgentInputSubmissionResult.Disposition`, `ThreadExecutionId`, `StartedAt`, `IsStarted`, `IsSteered` | `Admission` (`HpdAgentAdmission`: `Type`, `ThreadExecutionId`, `StartedAt`, `ClientInputId`, `IsStarted`, `IsJoined`, `IsQueued`, `IsDuplicate`) and `Result` |
| Studio `input.submit` result field `disposition` | `admission` |
