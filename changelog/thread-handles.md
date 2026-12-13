# Thread handles and the first thread

Creating a session now returns a handle on its first thread, and sessions no longer have a thread named `main`. A session's first thread gets a generated id, the session records it once, and a run that names the session but no thread goes there. This is a breaking change: code that treated `CreateSessionAsync` as returning a string, or that named a `main` thread, stops compiling or stops finding its thread.

```csharp
var chat = await runtime.CreateSessionAsync("support");
await chat.RunAsync("Hi, I'm Atlas.");
var answer = await chat.RunAsync("What's my name?");
```

## Added

- **`ThreadHandle`.** An address on one thread plus the runtime that serves it. It holds no state and every member delegates to the runtime.
  - Identity: `Key`, `SessionId`, `ThreadId`, `Runtime`.
  - Running: `RunAsync(string ...)`, `RunAsync(AgentInputEvent, ...)`, `RunStructuredAsync<T>`. An input that names another thread is refused with `ArgumentException`.
  - Requests and events: `RespondAsync(response)` and `Subscribe<TEvent>(...)`, scoped to this thread.
  - Structure: `ForkAsync`, `CreateChildAsync`, `Sibling(threadId)`, `DeleteAsync`.
  - Reading: `ProjectAsync`.
  - Equality: two handles are equal when they name the same thread on the same runtime. Handles are not serializable: store `Key` or the session id.
- **`AgentRuntime.Thread(ThreadKey)`** and **`Thread(sessionId, threadId)`**. They open a handle without reading the store; a missing session or thread fails on first use.
- **`AgentRuntime.OpenSessionAsync(sessionId)`.** It returns the session's first thread.
- **`Session.FirstThreadId`.** It is set when the session is created and never changes. Hosted `SessionDto` carries it as `firstThreadId`, so `POST /sessions` returns it.
- **`AgentTurnResult.Thread`** (`ThreadKey?`) and **`AgentTurnResult.EmptyOn(ThreadKey)`.** A run started without a session reports the session and first thread it created, so `runtime.Thread(result.Thread!.Value)` continues it.

## Changed

| Before | After |
| --- | --- |
| `Task<string> AgentRuntime.CreateSessionAsync(...)` | `Task<ThreadHandle>`; use `.SessionId` for the old value |
| `Task<string> AgentRuntime.CreateThreadAsync(...)` | `Task<ThreadHandle>`; use `.ThreadId` for the old value |
| `AgentTurnResult.SessionId`, `AgentTurnResult.ThreadId` | `AgentTurnResult.Thread` |
| `ChannelBinding.Agent(agentId, threadId = "main")` | `ChannelBinding.Agent(agentId, threadId = null)`; null answers on the session's first thread |
| `WorkflowBinding(workflowId, threadId = "main")` | `WorkflowBinding(workflowId, threadId = null)` |
| `string IChannelBindingHandler.GetThreadId(...)` | `string?`, with null for the first thread; `ChannelSendContext.ThreadId` carries the resolved thread |

- **Omitted thread.** A run, channel input or `OpenSessionAsync` that names a session but no thread uses its first thread. This holds even after forks, children or subagent threads exist.
- **Deleted first thread.** Once the first thread is deleted, omitting the thread throws `AmbiguousThreadException`, which lists the remaining threads. Nothing picks a replacement.
- **Sessions without a thread.** A session created through `ISessionStore.CreateSessionAsync` gets its first thread on its first run.
- **`runtime.RunAsync(string ...)`** throws `OperationCanceledException` when the agent shuts down before the input runs, instead of returning a result with no thread.
- **TypeScript.** `sessions.create()` returns a `thread` on `firstThreadId`.
- **TUI.** The local and hosted TUI runtimes open the local session's first thread by default.

## Migrating

- Replace `var sessionId = await runtime.CreateSessionAsync()` with `var chat = await runtime.CreateSessionAsync()`, then use `chat.RunAsync(...)`, or `chat.SessionId` and `chat.ThreadId` where you need ids.
- Replace `new ThreadKey(sessionId, "main")` with the handle's `Key`, or with the session's `FirstThreadId`.
- Sessions stored before this change have no `FirstThreadId`. Runs on them must name their thread; for those sessions, that is the old `main`.
