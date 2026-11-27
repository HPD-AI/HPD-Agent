# Thread Execution Lifecycle

A thread execution is one accepted input that owns a thread exclusively. It is different from a message turn, model request, tool call, workflow run, and the long-lived thread runtime.

Ownership has one authority: the `IThreadExecutionController` of the session store. Standalone runs, hosted inputs, subagents, goal continuations, and parent questions all acquire and read the same controller, so they agree on which execution is live. Acquiring commits `THREAD_EXECUTION_STARTED`; releasing ends every request the execution left unanswered (`AgentRequestTerminatedEvent`, `Abandoned`) and commits `THREAD_EXECUTION_FINISHED`. Both are published live as well as committed.

## From Input To Finish

The coordinating runtime follows one ordered lifecycle:

```text
submit input
  -> reserve the thread and assign ThreadExecutionId
  -> commit THREAD_EXECUTION_STARTED
  -> dispatch the input through HPD Agent
  -> commit THREAD_EXECUTION_FINISHED
  -> release the thread
```

One thread runs one execution at a time. By default a run on a busy thread waits for it; a run with `WhenBusy = AgentBusyBehavior.Reject` is refused instead. Active controls target the active execution immediately and never create another thread execution. Different threads can execute concurrently.

## Start A Run

`RunAsync(input)` returns an `AgentRun`. Await it for the result. Its `Started` task completes as soon as the run owns its thread, before the work finishes:

```csharp
var run = agent.RunAsync(input, new AgentRunOptions { WhenBusy = AgentBusyBehavior.Reject });

switch (await run.Started)
{
    case AgentRunStart.Started started:
        Console.WriteLine($"Running as {started.ThreadExecutionId}");
        break;
    case AgentRunStart.Busy busy:
        Console.WriteLine($"Thread busy with {busy.ActiveThreadExecutionId}");
        break;
}

var result = await run;
```

| `Started` | Meaning | Awaited result |
| --- | --- | --- |
| `AgentRunStart.Started` | The run owns the thread as this execution. | The run's result. |
| `AgentRunStart.Busy` | The thread was busy and the run asked to be rejected. | `AgentInputResult.Rejected` with the active execution id. |
| `AgentRunStart.NoExecution` | The input is a control, such as a response or a cancel. | The control's result. |

`Started` faults or cancels when the run ends before it starts. `run.Completion` is the result as a `Task<AgentInputResult>` for APIs that take a task. Hosted input submission uses `Reject`, which is why a busy thread returns `409 ThreadExecutionActive`.

The finish event has exactly one terminal outcome:

| Outcome | Error | Meaning |
| --- | --- | --- |
| `Succeeded` | none | The accepted input completed normally. |
| `Cancelled` | none | Cancellation ended the accepted input. |
| `Failed` | required `ThreadExecutionError` | Execution ended with a structured failure. |

`FinishedAt` records when the accepted input became terminal. The start and finish correlate through the same `ThreadExecutionId`.

The coordinator attempts to commit the finish event before releasing ownership. In `0.9.7`, release removes the in-process lease in a `finally` block even if finish persistence fails. A failed finish therefore leaves a committed start without a terminal fact; historical projection reports that execution as `Interrupted`, while the thread is available for new work.

## Live Ownership And Durable History

`activeExecution` is the runtime coordinator's authoritative present-tense ownership state. `THREAD_EXECUTION_STARTED` and `THREAD_EXECUTION_FINISHED` are durable historical facts used by projections and rehydration.

Replaying an old start event does not reserve the live thread. If recovery finds a committed start without a matching finish, historical execution projection reports `Interrupted`. `Interrupted` describes recovery from an incomplete historical pair; it is not a normal `ThreadExecutionOutcome` emitted by a functioning coordinator.

This separation matters for clients:

- use execution events to render history;
- use `activeExecution` to decide whether the thread is busy;
- use the live active execution id as steering and interruption authority;
- never infer present ownership from journal replay alone.

## Control An Active Execution Safely

Steering is a `UserMessagesInputEvent` with `Delivery = AgentInputDelivery.Steer` and the active `ThreadExecutionId`. Exact-execution cancellation is a `CancelInputEvent` with the same session, thread, and execution id:

```csharp
var result = await agent.RunAsync(new CancelInputEvent
{
    SessionId = sessionId,
    ThreadId = "main",
    ThreadExecutionId = activeExecutionId,
    Reason = "stop pressed"
});
```

The result is `AgentInputResult.Control` carrying the disposition. A `CancelInputEvent` targets exactly one thing: an execution (`SessionId`, `ThreadId`, `ThreadExecutionId`) or a runtime-owned operation (`OperationId`). Naming both, or neither, is rejected with `ArgumentException`. The awaited run that was cancelled observes `OperationCanceledException`.

Steering and execution cancellation both compare the requested id with the current live execution before dispatching:

| `AgentInputDisposition` | Meaning |
| --- | --- |
| `Accepted` | The matching active execution owns the control. |
| `NoActiveExecution` | The thread has no active execution. |
| `ActiveExecutionMismatch` | A different execution currently owns the thread. |
| `ActiveInputNotSteerable` | Steering targeted an active input that is not a message execution. |
| `ExecutionFinishing` | The active execution has closed steering acceptance. |

Do not automatically retry a mismatch. The reported active execution may be newer work started by another client.

Accepted steering is committed as ordinary thread-history messages with `AgentMessageSource.Steering`, then becomes visible to the same execution before its next model request. It does not emit another execution start or finish.

## Background Correlation

Work created during an execution may carry `OriginatingThreadExecutionId` after the execution has released the thread. This identifies provenance only. It does not extend ownership or make the originating execution active again.

## Hosted Projection

Hosting exposes two separate views:

- `/executions` returns historical thread executions;
- thread `/state` returns the live `activeExecution` and pending requests.

On restart or reconnection, rebuild transcript and historical status from committed events, then reconcile present-tense controls with authoritative runtime state. See [Hosted Lifecycle And Recovery](../hosting/hosted-lifecycle-and-recovery.md) and [Canonical Thread Journal](canonical-thread-journal.md).
