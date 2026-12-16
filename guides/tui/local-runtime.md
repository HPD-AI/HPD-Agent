# Local runtime

In this setup the agent runs in the same process as the terminal app. You build an `AgentRuntime`, wrap it in a host, and hand the services to `AgentThread`.

## Build the runtime and the services

```csharp
var config = new AgentConfig { Name = "assistant", AllowUserQuestions = true }
    .WithInstructions("You are a helpful assistant.")
    .WithProvider("openrouter", "qwen/qwen3.7-plus")
    .WithCompaction(compaction => compaction with
    {
        Automatic = new AutomaticCompactionPolicy
        {
            Trigger = new ContextPercentageCompactionTrigger(TotalInputTokens: 128_000, Percentage: 0.8),
            Compaction = new CompactionSpecification
            {
                Point = new CompactAtCurrentHead(),
                Strategy = new SummarizingCompaction()
            }
        }
    });

var runtime = await new AgentRuntimeBuilder()
    .WithFileSessionStore(".data/sessions")
    .WithAgentStore(".data/agents")
    .WithPermissions()
    .AddAgent("assistant", config, isDefault: true)
    .BuildAsync();

var host = new HPDAgentHost(runtime);
var services = HPDAgentHostingServices.Create(host);
```

`new AgentRuntimeBuilder()` uses the provider composition generated for your app, so reference the provider packages you use (for example `HPD-Agent.Providers.OpenRouter`). Dispose the host (`await host.DisposeAsync()`) when the app exits.

The session store is the runtime's. Without a call to `WithFileSessionStore` the runtime keeps sessions in memory. Which agent definitions, tools and permission handling exist is also decided here; the TUI only shows and answers what the runtime does.

## Open a thread

`AgentThread.OpenAsync` takes the services, a dispatcher and a `ThreadTarget`. `app.AsThreadDispatcher()` adapts the HPD-TUI application so thread events are applied on the UI thread.

```csharp
// A thread that does not exist yet. The first message creates its session and thread.
var draft = ThreadTarget.Draft("assistant");

// A thread that exists. Opening throws InvalidOperationException if it is not found.
var session = await services.Sessions.GetSessionAsync(sessionId)
    ?? throw new InvalidOperationException($"No session {sessionId}.");
var existing = ThreadTarget.Existing(sessionId, session.FirstThreadId ?? "main", "assistant");

var thread = await AgentThread.OpenAsync(
    services,
    app.AsThreadDispatcher(),
    existing,
    new AgentThreadOptions { Hierarchy = AgentEventHierarchy.ThreadAndDescendants });
```

A draft is observed once its first submit has created it, then `thread.Target` becomes the existing thread. The agent id on the target is the agent that runs submitted input; `null` runs the default agent.

`AgentThreadOptions`:

| Option | Default | Meaning |
| --- | --- | --- |
| `Hierarchy` | `ExactThread` | `ThreadAndDescendants` also follows the threads your subagents run in, so their work and requests appear in this thread. |
| `LoadHistory` | `true` | Read the thread's history before its live events. |
| `Extensions` | none | Thread extensions that keep state and rows. See [Extensions](./extensions.md). |

Opening reads the history, then the thread's state (the running execution and the requests waiting, subagents' included), then the live events. Requests that were already waiting are shown.

## Show the thread

```csharp
var mapping = thread.MapTranscript(transcript, new AgentTranscriptOptions
{
    Work = WorkDisplay.Grouped,
    ShowReasoning = true,
    ShowRequests = true
});

var requests = thread.ShowRequestsWith(dialogs, new AgentRequestOptions
{
    Presentation = DialogPresentation.Inline
});

requests.ClientTool("GetClipboard", (call, cancellationToken) => ValueTask.FromResult<object?>("copied text"));
```

`MapTranscript` writes into a `TranscriptModel`; draw it with a `TranscriptView` whose renderers include `AddAgentCells()`. Call it on the dispatcher, or before `app.RunAsync()` as the sample does. `ShowRequestsWith` shows permission, question and client-tool requests as dialogs one at a time and sends each answer to the thread that asked. Options for both are in [Composition](./composition.md).

Dispose them in this order when you are done: `requests`, `mapping`, `thread`, then your views and the app.

```csharp
requests.Dispose();
mapping.Dispose();
await thread.DisposeAsync();
```

## Send, cancel and the other actions

All writes go through `thread.Actions`. Calls return results instead of throwing for expected failures.

```csharp
thread.Actions.RunConfig = new AgentRunConfig().WithProvider("openrouter", "qwen/qwen3.7-plus");

var sent = await thread.Actions.SubmitAsync(text);
if (sent.Status != AgentServiceStatus.Success)
    Console.Error.WriteLine(sent.ErrorMessage ?? sent.Status.ToString());

await thread.Actions.CancelAsync("user pressed Esc");
await thread.Actions.CompactAsync();
await thread.Actions.NewThreadAsync();
await thread.Actions.ForkAsync();
await thread.Actions.RenameSessionAsync("Release notes");
```

- `SubmitAsync` shows the message at once as an optimistic message, creates the session and thread first if the target is a draft, and layers `RunConfig` under any run configuration you pass to the call. While a turn is running, the message joins that turn. While a request waits for an answer it returns a validation failure with the code `RequestPending`.
- `CancelAsync` stops the thread's running execution.
- `CompactAsync` compacts the history at its current head with a summary. A `ThreadCompactionRequest` overload lets you choose the point and strategy. The thread is drawn again from the compacted history.
- `NewThreadAsync` creates a thread in the current session (or a session, from a draft) and shows it. `ForkAsync` copies the thread and shows the fork.
- `NavigateAsync(ThreadTarget)` shows another thread. Observation restarts and the projection starts again from that thread's history.
- Answering requests (`ApproveAsync`, `DenyAsync`, `AnswerQuestionAsync`, `AnswerClientToolAsync`) is what `ShowRequestsWith` calls for you.

Automatic compaction is not an action. Configure it on the agent as above; the thread simply receives the compacted history.

## Sessions, threads and agents

Anything about what is stored goes through the services, not the thread.

```csharp
var sessions = await services.Sessions.SearchSessionsAsync();
var created = await services.Sessions.CreateSessionAsync();
var threads = await services.Threads.ListThreadsAsync(sessionId);
var agents = await services.Agents.ListAgentsAsync();
```

The sample's `/sessions`, `/thread` and `/agents` commands are built on these calls and `NavigateAsync`. A session's title is `SessionDto.Title`; `RenameSessionAsync` sets it. Which message titles an untitled session is the sample's own choice: it uses the first message you send, once per app run.

## Subagents

With `Hierarchy = ThreadAndDescendants`, subagent work appears in the parent transcript, indented by depth. To open a subagent's own thread, as the sample's `/subagents` does, list the session's threads and navigate to a child of the current one:

```csharp
if (thread.Target.Key is not { } parent)
    return;

var threads = await services.Threads.ListThreadsAsync(parent.SessionId);
var children = (threads.Value ?? [])
    .Where(child => child.ParentThread == parent)
    .OrderByDescending(child => child.LastActivity)
    .ToArray();

var opened = await thread.Actions.NavigateAsync(
    ThreadTarget.Existing(parent.SessionId, children[0].Id, thread.Target.AgentId));
```

The sample lets the user pick from `children` with a select dialog. A thread does not record which agent it belongs to, so the child opens under the agent you pass.

## Watch for problems

```csharp
thread.Faulted += fault => Console.Error.WriteLine($"{fault.Kind}: {fault.Exception.Message}");
thread.FeedChanged += feed => Console.WriteLine(feed);
thread.Changed += changes => Console.WriteLine(thread.Projection.Activity.Status);
```

- `Faulted` reports a failed listener, a feed failure (observing the thread failed; it is retried) or a request that could not be shown. A listener that throws is disabled and the others keep running.
- `FeedChanged` reports `Idle` (a draft), `Connecting`, `Live`, `Reconnecting` or `Stopped` (the thread no longer exists).
- `thread.Projection` holds the state a status line needs: `Activity`, `PendingRequests`, `ContextUsage`, `Error` and more. Read it on the dispatcher.

## Related

- [Terminal UI overview](./overview.md)
- [Composition](./composition.md)
- [Hosted runtime](./hosted-runtime.md)
