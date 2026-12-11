# Thread History And Forking

Threads let one session hold multiple replayable paths. A thread can be created directly, forked
from a message id or the pre-message root, updated for UI metadata, listed with thread-tree
information, and deleted subject to graph-integrity and active-mutation rules.

There are two public ways to work with threads:

- Direct in-process `AgentRuntime` APIs, where your code calls methods on the runtime, which owns the session store.
- ASP.NET Core hosted APIs, where clients use HTTP routes and DTOs exposed by
  `MapHPDAgent(...)`.

## Direct Runtime API

Use direct APIs when your application owns the `AgentRuntime`:

```csharp
var chat = await runtime.CreateSessionAsync("review-session");

await chat.RunAsync("Draft the first answer.");

var shortAnswer = await chat.ForkAsync(
    "short-answer",
    fromMessageId: messageId,
    new ThreadForkOptions { Name = "Short answer", Tags = ["draft"] });

var notes = await runtime.CreateThreadAsync(
    chat.SessionId,
    threadId: "notes",
    name: "Notes",
    description: "Scratch thread",
    tags: ["scratch"],
    metadata: new Dictionary<string, object?> { ["owner"] = "u-1" });

// A thread can sit beneath another; observers see it there, live and after a restart.
var research = await chat.CreateChildAsync("research");
```

Direct APIs use the runtime's in-memory session store unless `AgentRuntimeBuilder` configures another. `CreateSessionAsync(...)` creates the session and
its first thread, with a generated id, and returns a `ThreadHandle` on it. `CreateThreadAsync(...)`,
`ForkAsync(...)` and `CreateChildAsync(...)` return handles on the threads they create; `CreateChildAsync(...)`
is `CreateThreadAsync(...)` with this thread as `parent`. `CreateThreadAsync(...)` and `ForkThreadAsync(...)` write the name,
description, tags, and metadata with the new thread, so it is never visible without them.
`CreateThreadAsync(...)` throws `ThreadExistsException` when the session already has that thread id, and
`SessionNotFoundException` when the session or the `parent` thread does not exist. The parent is stored with the thread, as subagent threads store theirs; workflows put a run's thread beneath the thread that started it and node threads beneath the run's thread. Retrying a fork with the same
`ThreadForkOptions.ForkId` returns the same fork; retrying it with a different name, description, tags,
metadata, or compaction throws `thread_fork_operation_payload_conflict`. `ForkAsync(...)` forks the whole thread
when `fromMessageId` is omitted and generates the new id when `newThreadId` is omitted. To read the fork's
`ForkId`, status or boundary, call `runtime.ForkThreadAsync(...)`, which returns a `ThreadForkResult`; use
`fork.Target.ThreadId` for the new thread id. Both accept `ThreadForkOptions` for programmatic fork behavior
such as fork compaction.

### The First Thread

A session records the thread it was created with as `Session.FirstThreadId`. It is set once and never
changes. A run, a channel input, or `OpenSessionAsync(sessionId)` that names the session but no thread uses
the first thread, however many forks or subagent threads the session has since gained.

The first thread is not protected. Once it is deleted, omitting the thread throws
`AmbiguousThreadException`, which lists the session's remaining threads; nothing picks a replacement, so
name the thread with `runtime.Thread(sessionId, threadId)`. A session created directly through
`ISessionStore.CreateSessionAsync(...)`, without a thread, gets its first thread on its first run.
Sessions stored before `FirstThreadId` existed have none and must name their thread.

## Branch Navigation

`GetThreadGraphAsync(sessionId)` returns a `ThreadGraph`: the session's thread descriptors and its
fork groups. A fork group is one branch choice. It gathers a source thread and the forks that
diverge from the same message, so a UI can show "‹ 2 / 3 ›" on that message:

```csharp
var graph = await runtime.GetThreadGraphAsync(sessionId);
foreach (var group in graph?.ForkGroups ?? [])
{
    foreach (var member in group.Members)
        Console.WriteLine($"{group.Id}: {member.Thread.Key.ThreadId} at message {member.ChoiceMessageIndex}");
}
```

A fork of a fork that branches at a message both share is grouped under the thread that first
held that message, so every branch at one point of the conversation appears together. Each
member's `ChoiceMessageId` and `ChoiceMessageIndex` name the message in that branch where the
control belongs. The graph covers one session and reads only forks and their lineage in full.
The hosted `GET /sessions/{sessionId}/thread-graph` route and the TUI return the same groups.

## ASP.NET Core Hosted Routes

Thread routes are scoped by `sessionId` and `threadId`; threads belong to no agent. Only fork names an agent, with an optional `agentId` in its body, because that agent's definition supplies the fork's compaction defaults; omitted, the default agent's. In process, `ThreadForkOptions.AgentId` does the same.

| Operation | Route |
| --- | --- |
| List threads | `GET /sessions/{sessionId}/threads` |
| Get thread | `GET /sessions/{sessionId}/threads/{threadId}` |
| Create thread | `POST /sessions/{sessionId}/threads` |
| Fork thread | `POST /sessions/{sessionId}/threads/{threadId}/fork` |
| Update thread | `PATCH /sessions/{sessionId}/threads/{threadId}` |
| Delete thread | `DELETE /sessions/{sessionId}/threads/{threadId}?recursive=false` |
| Observe thread events | `GET /sessions/{sessionId}/threads/{threadId}/events?after={appliedCursor}` |

## Hosted Create A Thread

Creating a thread accepts a `CreateThreadRequest` with a thread id plus optional name, description, tags, and metadata. If the thread id is blank, the service can generate one.

Creating a thread with an existing id returns a conflict. A thread created this way starts as its own path rather than a fork from another thread.

## Hosted Fork From A Message

Forking accepts a `ForkThreadRequest`:

```json
{
  "newThreadId": "try-short-answer",
  "fromMessageId": "message-id-to-fork-from",
  "name": "Short answer",
  "description": "A shorter response path",
  "tags": ["draft"],
  "metadata": {
    "uiColor": "green"
  }
}
```

`fromMessageId` is optional. A string is an inclusive committed-message fork point; `null`
creates a root fork before any source messages. If a supplied message id is not present on the
source thread, the hosted API returns a validation error.

The new thread records its source thread and fork point. Persistent thread-scoped middleware state is copied to the new thread when the fork is committed and then evolves independently.

## Hosted Update Thread Metadata

Thread updates accept optional name, description, tags, and metadata. Metadata is merged: values add or overwrite keys, and null removes keys.

Use thread metadata for UI labels, filters, annotations, and runtime hints that belong to a single path.

## Delete Threads

The first thread is not protected. It can be deleted, like any thread, when it has no children
and no conflicting thread operation; after that, a run must name its thread (see
[The First Thread](#the-first-thread)). Deleting the last thread leaves the session intact with
zero threads. `handle.DeleteAsync(recursive)` deletes the handle's thread.

`DeleteThreadAsync` throws `ThreadHasChildrenException`, with the `ChildThreadIds`, when the
thread has forks and `recursive` is false. It throws `ThreadExecutionActiveException`, with the
`ThreadExecutionId`, when the thread or a descendant has a live execution; nothing is deleted.

In the hosted API, deleting a thread with children returns `400 HasChildren` unless
`recursive=true`. Recursive deletion must also be enabled by server configuration; when it is
disabled, a recursive delete of a thread with children returns `400 RecursiveDeleteDisabled`. A
thread with a live execution returns `409 ThreadExecutionActive`.

## Read Thread Events

Hosted clients open the thread observation route with their last successfully applied position. The SSE stream first yields canonical catch-up events and then remains attached for future commits. The cursor is the journal sequence number; for example, `after=41` continues after sequence 41. Omitting `after` starts at sequence zero, where complete reconstruction begins.

In-process consumers use `ISessionStore.ReadThreadEventsAsync(...)` for finite, bounded cursor reads or `ObserveThreadEventsAsync(...)` for catch-up plus future commits. Both surfaces decode the same canonical `AgentEvent` values in ascending sequence order.

Thread descriptors, lists, and existence checks use storage-native metadata and do not project the complete journal. Full semantic reconstruction is an explicit projection operation.

For UI projection guidance, see [Render An Event Stream](render-an-event-stream.md). For storage and observation guarantees, see [Canonical Thread Journal](canonical-thread-journal.md).

## Thread History Compaction

Thread-history compaction appends `THREAD_HISTORY_COMPACTION_CHECKPOINT` to the journal. The journal keeps every source event, and the history projection applies the checkpoint, so clients can retain, collapse, or mark compacted ranges during hydration.

For the full model, see [Compaction](compaction.md).

## Forking After Compaction

Forking uses a message id from the thread. Use projected thread messages as the source of forkable message ids.

## Fork And Compact

Fork compaction uses the shared compaction engine during the pre-commit fork hook. The target is compacted after source projection and before its initial journal is saved.

The source thread is unchanged. The target thread starts with the compacted semantic history and a `THREAD_HISTORY_COMPACTION_CHECKPOINT` describing the fork result.

Hosted `ForkThreadRequest.Compaction` accepts the same inherit, disabled, or enabled union as `ThreadForkOptions.Compaction`. Omitting it inherits the server-side configuration.

The middleware hook for this phase is `BeforeThreadForkCommitAsync`. It receives the source thread, the in-memory target thread, the fork point, and `ThreadForkOptions`. This is the place for middleware that needs to change the target thread before it becomes durable. After the fork is committed, durable thread events such as `THREAD_CREATED` with fork metadata and later `THREAD_UPDATED` changes describe the committed thread state; they are not mutation hooks.
