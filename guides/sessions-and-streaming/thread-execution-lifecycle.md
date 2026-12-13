# Thread Execution Lifecycle

A thread execution is one accepted input that owns a thread exclusively. It is different from a message turn, model request, tool call, workflow run, and the long-lived thread runtime.

Ownership has one authority: the session store's execution controller. Standalone runs, hosted inputs, subagents, goal continuations, and parent questions all acquire and read the same controller, so they agree on which execution is live. Acquiring commits `THREAD_EXECUTION_STARTED`; releasing ends every request the execution left unanswered (`AgentRequestTerminatedEvent`, `Abandoned`) and commits `THREAD_EXECUTION_FINISHED`. Both are published live as well as committed.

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

One thread runs one execution at a time, whichever agent runs it. What a run does when its thread is busy is its `WhenBusy` option. Active controls target the active execution immediately and never create another thread execution. Different threads can execute concurrently.

| `WhenBusy` | When the thread is busy |
| --- | --- |
| `Join` (default) | A user message joins the running turn when that turn is the same agent's and still accepts input. Anything else waits, as `Queue`. |
| `Queue` | Waits for the thread, behind any agent's execution, then runs as a turn of its own. Waiting runs start in the order they arrived. |
| `Interrupt` | Cancels the running execution, whichever agent runs it, then runs once the thread is free. |
| `Reject` | Does not run. |

`WhenBusy` is set by the host on `AgentRunOptions`, not on the input, so a remote client cannot interrupt another caller's turn. A run that leaves it unset uses the agent's `AgentConfig.WhenBusy`, which defaults to `Join`:

```csharp
var support = new AgentConfig { Name = "support", WhenBusy = AgentBusyBehavior.Queue };
```

Hosted user messages use the agent's default; other hosted work always queues.

## Start A Run

`runtime.RunAsync(input)` returns an `AgentRun`. The input names the agent that runs it in `AgentId`; an input that names none runs the runtime's default agent. Await it for the result. Its `Started` task completes with the run's `AgentAdmission` as soon as that is decided, before the work finishes:

```csharp
var run = runtime.RunAsync(input, new AgentRunOptions { WhenBusy = AgentBusyBehavior.Queue });

switch (await run.Started)
{
    case AgentAdmission.Started started:
        Console.WriteLine($"Running as {started.ThreadExecutionId}");
        break;
    case AgentAdmission.Queued queued:
        Console.WriteLine($"Waiting for {queued.ActiveThreadExecutionId}");
        break;
}

var result = await run;
```

A `ThreadHandle`, such as `chat` from `runtime.CreateSessionAsync()` or `runtime.OpenSessionAsync(sessionId)`, has the same `RunAsync(input, options)`. It fills in the input's session and thread, and refuses an input that already names a different thread with `ArgumentException` (`ThreadHandleMismatch`). The samples below use `chat`.

| `Started` | Meaning | Awaited result |
| --- | --- | --- |
| `AgentAdmission.Started` | The run owns the thread as this execution. | The run's result. |
| `AgentAdmission.Interrupted` | The run cancelled the execution that held the thread and owns it as this execution. | The run's result. |
| `AgentAdmission.Queued` | The run waits behind the active execution. Its own execution appears on the thread's events when it starts. | The run's result. |
| `AgentAdmission.Joined` | The user message joined the running turn of this execution. | `AgentInputResult.NotRun` with the same admission. |
| `AgentAdmission.Rejected` | The thread was busy and the run asked not to wait. | `AgentInputResult.NotRun` with the same admission. |
| `AgentAdmission.Duplicate` | The session already received an input with this `ClientInputId`. | `AgentInputResult.NotRun` with the same admission. |
| `AgentAdmission.NoExecution` | The input is a control, such as a response or a cancel. | The control's result. |

`Started` faults or cancels when the run ends before it is admitted. `run.Completion` is the result as a `Task<AgentInputResult>` for APIs that take a task. Hosted input submission runs user messages with `Join` and other work with `Queue`: a second compaction on a busy thread answers `queued` and runs after the active turn.

## Retry An Input Safely

Give work a `ClientInputId` when the caller may send it again, for example after a timeout. The session store records each `ClientInputId` the session receives. An input that repeats one does not run: it is admitted as `AgentAdmission.Duplicate`, whichever thread it names, and is not joined into a running turn.

The store remembers receipts for `SessionStoreOptions.InputReceipts`, by default seven days and at most 10,000 per session, oldest first:

```csharp
var runtime = await new AgentRuntimeBuilder()
    .WithSessionStore(store, options => options.InputReceipts = new InputReceiptRetention(TimeSpan.FromDays(1), 1_000))
    .AddAgent("assistant", config)
    .BuildAsync();
```

A retry after the window, or after the cap pushed the receipt out, runs again. Inputs without a `ClientInputId`, controls, and work a coordinator assigns are never checked. Deleting the session deletes its receipts. A durable store keeps them across restarts.

## Send A Message While A Turn Runs

A `UserMessagesInputEvent` names no execution. When the thread's running turn is the same agent's message turn and still accepts input, the message joins it: `Started` reports `AgentAdmission.Joined` with the running execution id, and the turn reads the message before its next model request. Otherwise the message waits and starts the next turn.

```csharp
var run = chat.RunAsync(new UserMessagesInputEvent
{
    Messages = [new ChatMessage(ChatRole.User, "Also check the tests")]
});

if (await run.Started is AgentAdmission.Joined joined)
    Console.WriteLine($"Joined {joined.ThreadExecutionId}");
```

A joined message is committed as an ordinary thread-history message with `AgentMessageSource.Steering`. It does not emit another execution start or finish. When the turn is cancelled or fails before reading joined messages, the agent answers all of them in one follow-up turn.

## Which Inputs A Turn Answers

`THREAD_EXECUTION_STARTED` lists the inputs the turn answers in `Inputs`, one `AgentTurnInput(ClientInputId, AuthorId, AuthorName)` per input, in the order they were sent. A follow-up turn of joined messages lists every one of them. The list is stored with the event, so it survives replay and restarts. A message that joins a turn after it started is not added to that turn's start event.

A message names its sender with `AuthorName` and, for a stable identity, an author ID:

```csharp
var message = new ChatMessage(ChatRole.User, "Ship it") { AuthorName = "Ada" }.WithAuthorId("user-42");
var authorId = message.GetAuthorId();
```

Both are stored with the message. Over HTTP the author ID is the message's `additionalProperties["hpd.message.authorId"]`.

## Say Something Without A Model Call

`SayAsync` writes text to a thread as an assistant message, with no model call: a greeting, an announcement, "one moment while I check". Observers get ordinary text events, and the model sees the message in history on the next turn.

```csharp
await runtime.SayAsync(chat.Key, "Welcome back!");
```

On the runtime it runs as its own execution and always waits behind any running turn. Input hooks see it; no turn hooks run. It returns once the message is committed. If an input hook cancels it, nothing is written. It runs on the default agent unless you name one, and `options` gives its events their labels and event root:

```csharp
await runtime.SayAsync(
    thread,
    "Your order has shipped.",
    new AgentRunOptions { Labels = new Dictionary<string, string> { ["source"] = "orders" } },
    agentId: "support");
```

Inside an execution, call `SayAsync` on the context instead: `HookContext`, `FunctionExecutionContext`, `BeforeInputContext` or `AfterInputContext`. The text joins the current execution's output and is committed before the model reply that follows. Text said from a tool is committed when the tool returns, because a message cannot sit between a tool call and its result. If `BeforeInputAsync` says something and then cancels the input, the said text is that input's only output and is still committed. The context's `SayAsync` throws once its execution has ended, and on control inputs such as cancel, which hold no thread lease.

## Replace A Message

`ReplaceMessageAsync` replaces a message already written, such as the part of a spoken reply the caller actually heard. The replacement keeps the message's ID, the model sees it in history on the next turn, and observers get `ThreadMessageReplacedEvent`. Like `SayAsync`, it runs as its own execution, waits behind any running turn, and takes `options` and `agentId`.

```csharp
await runtime.ReplaceMessageAsync(
    thread,
    messageId,
    new ChatMessage(ChatRole.Assistant, "Your order shipped on Monday"),
    reason: "heard");
```

The replacement is the whole message, so give it the role it keeps. An ID the thread does not have throws `ThreadMessageNotFoundException`.

## Choose A Message's ID

A user message keeps a `MessageId` you set, for example to tie a live caption to the stored message. An ID already on the thread is refused with `ThreadMessageExistsException` before anything is written. To resend an input safely, repeat its `ClientInputId` instead: the repeat is admitted as a duplicate.

## How An Execution Ends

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
- use the live active execution id as interruption authority;
- never infer present ownership from journal replay alone.

## Inspect A Thread's Execution

`runtime.Executions` reads execution state in process, for every agent of the runtime. It never starts or controls work; that goes through `RunAsync`.

```csharp
var thread = chat.Key;

var active = await runtime.Executions.GetActiveAsync(thread);
if (active.IsActive)
    Console.WriteLine($"{active.ThreadExecutionId} started at {active.StartedAt}");

var state = await runtime.Executions.GetStateAsync(thread);
if (state is not null)
    Console.WriteLine($"Journal head {state.Head.SequenceNumber}; busy: {state.Active.IsActive}");

var activity = await runtime.Executions.GetActivityAsync(thread);
Console.WriteLine($"{activity.Status}: {activity.Report}");

foreach (var execution in await runtime.Executions.ListAsync(thread) ?? [])
    Console.WriteLine($"{execution.ThreadExecutionId} by {execution.AgentId}: {execution.Status}");

// Where an agent has run: its executions across sessions, newest first.
foreach (var execution in await runtime.Executions.QueryAsync(new ThreadExecutionQuery("planner", MaxCount: 50)))
    Console.WriteLine($"{execution.SessionId}/{execution.ThreadId}: {execution.Status}");
```

| Method | Returns |
| --- | --- |
| `GetActiveAsync(thread)` | The live execution as an `ActiveThreadExecutionLookup`: `IsActive`, `ThreadExecutionId`, the `AgentId` of the agent running it, and `StartedAt`. |
| `GetStateAsync(thread)` | The journal head and the live execution together, or null when the thread does not exist. An execution that started but has no live owner, such as one interrupted by a restart, is finished as failed first, so the state never reports work that is no longer running. |
| `GetActivityAsync(thread)` | The latest execution's `Status`, the `Report` it submitted, and how many user questions, parent questions, and other requests it is waiting on. |
| `ListAsync(thread)` | Every execution of the thread as a `ThreadExecution`, oldest first, whichever agent ran it, or null when the thread does not exist. The live execution is `active` even before its start event is readable. |
| `QueryAsync(query)` | One agent's executions across the store, newest first, as `ThreadExecution` values. `ThreadExecutionQuery` names the agent and optionally one `SessionId` and a `MaxCount`. The store finds the runs from its execution-start rows without reading journals; each run is then read the way `ListAsync` reads it. |
| `GetAsync(thread, threadExecutionId)` | One `ThreadExecution`, or null when the thread or execution does not exist. |
| `WaitForFinishAsync(thread, threadExecutionId)` | The execution once it has ended. It follows the thread's committed events instead of polling, and returns at once for an execution that already ended. Cancelling the token stops the wait, not the execution. |

A `ThreadExecution` carries the agent, `Status`, `StartedAt`, `FinishedAt`, the `Error` of a failed execution, the operations it registered, and `Models`: the distinct `ThreadExecutionModel(ProviderKey, ModelId)` pairs its model calls used, in the order it first used them. Either part is null when the client did not report it. `Status` is one of the `ThreadExecutionStatus` values: `active`, `succeeded`, `failed`, `cancelled`, or `interrupted` for an execution that started but has no live owner and no finish. `IsTerminal` is true for every status but `active`.

`GetActivityAsync` statuses are `idle`, `running`, `waiting for parent`, `waiting for user`, `waiting for input`, `finishing`, `completed`, `stopped without result`, `failed`, `cancelled`, and `runtime unavailable`. A subagent's executions are the executions of its child thread, so the same calls inspect a subagent.

Read the journal head and the live execution from one `GetStateAsync` call when a client renders history and then decides whether the thread is busy. The hosted thread state route returns the same pair.

## Control An Active Execution Safely

Exact-execution cancellation is a `CancelInputEvent` with the session, thread, and active execution id:

```csharp
var result = await runtime.RunAsync(new CancelInputEvent
{
    SessionId = chat.SessionId,
    ThreadId = chat.ThreadId,
    ThreadExecutionId = activeExecutionId,
    Reason = "stop pressed"
});
```

The result is `AgentInputResult.Control` carrying the disposition. Cancellation is accepted as soon as the execution's token is cancelled; to wait until the execution has ended, call `runtime.Executions.WaitForFinishAsync(thread, activeExecutionId)`. A `CancelInputEvent` targets exactly one thing: an execution (`SessionId`, `ThreadId`, `ThreadExecutionId`) or a runtime-owned operation (`OperationId`). Naming both, or neither, is rejected with `ArgumentException`. The awaited run that was cancelled observes `OperationCanceledException`.

A cancel that may be retried, for example after a timeout, sets a `ClientInputId`. A repeat answers with the first cancel's disposition, so a retry after the first cancel landed is `Accepted`, not `NoActiveExecution`. The session store keeps the dispositions as it keeps the inputs it received (see [Retry An Input Safely](#retry-an-input-safely)). Repeating a cancel never stops anything else, because it names one execution or operation.

Cancellation compares the requested id with the current live execution before dispatching:

| `AgentInputDisposition` | Meaning |
| --- | --- |
| `Accepted` | The matching active execution owns the control. |
| `NoActiveExecution` | The thread has no active execution. |
| `ActiveExecutionMismatch` | A different execution currently owns the thread. |

Do not automatically retry a mismatch. The reported active execution may be newer work started by another client.

## Background Correlation

Work created during an execution may carry `OriginatingThreadExecutionId` after the execution has released the thread. This identifies provenance only. It does not extend ownership or make the originating execution active again.

## Hosted Projection

Hosting exposes two separate views:

- `/executions` returns historical thread executions;
- thread `/state` returns the live `activeExecution` and pending requests.

On restart or reconnection, rebuild transcript and historical status from committed events, then reconcile present-tense controls with authoritative runtime state. See [Hosted Lifecycle And Recovery](../hosting/hosted-lifecycle-and-recovery.md) and [Canonical Thread Journal](canonical-thread-journal.md).
