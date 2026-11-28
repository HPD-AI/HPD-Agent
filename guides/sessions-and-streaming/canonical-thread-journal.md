# Canonical Thread Journal

Every projectable thread-scoped `AgentEvent` has one canonical lifecycle:

```text
propose event
  -> validate scope, identity, codec, and size
  -> atomically append to the configured ISessionStore
  -> receive its authoritative ThreadSequenceNumber
  -> publish that exact committed value
  -> replay that exact value later
```

The journal is the public source of truth for transcript reconstruction, model projection, reconnect catch-up, multi-client convergence, run recovery, and custom offline projections.

## Canonical Invariants

A committed event preserves:

- concrete event type from the selected application composition;
- payload and stable `EventId`;
- session and thread scope;
- authoritative positive `ThreadSequenceNumber`;
- relative journal order.

Historical, catch-up, and live delivery preserve the event value. Delivery context may control batching or animation independently of the payload.

The session store assigns `ThreadSequenceNumber` at commit. The journal is append-only: every append receives the next contiguous sequence numbers, and committed events are never replaced or removed. Compaction appends a checkpoint rather than rewriting history. Generic event routing keeps its infrastructure order separate from the domain event.

Consumers resume with `ThreadJournalCursor(SequenceNumber)`. `ThreadJournalCursor.Start` is the position before the first event.

## `ISessionStore`

`ISessionStore` remains one storage-provider abstraction. Providers implement operations with bounded semantics:

```csharp
ValueTask<ThreadEventAppendResult> AppendThreadEventsAsync(
    ThreadKey thread,
    IReadOnlyList<AgentEvent> events,
    ThreadAppendCondition condition = default,
    CancellationToken cancellationToken = default);

ValueTask<ThreadDescriptor?> GetThreadAsync(...);
IAsyncEnumerable<ThreadDescriptor> ListThreadsAsync(...);
ValueTask<ThreadEventHead?> GetThreadEventHeadAsync(...);
IAsyncEnumerable<ThreadEventBatch> ReadThreadEventsAsync(...);
IAsyncEnumerable<ThreadEventBatch> ObserveThreadEventsAsync(...);
IAsyncEnumerable<ThreadExecutionStart> ListExecutionStartsAsync(ThreadExecutionQuery query, ...);
```

`ReadThreadEventsAsync` uses an exclusive cursor, optional inclusive sequence boundary, and a server-enforced batch count. `ObserveThreadEventsAsync` catches up from the cursor, registers without a missed-wakeup gap, and then waits for future commits.

`ListExecutionStartsAsync` returns one agent's `ThreadExecutionStart` rows (execution, agent, thread, start time), newest first. A store records a row in the same write that appends each `ThreadExecutionStartedEvent`, so the lookup reads no journal, and it removes a thread's rows when the thread or its session is deleted. The file store keeps the rows in each thread's derived descriptor and rebuilds them from the journal when the descriptor is stale.

The commit notification is only a wakeup. Readers always reread the committed journal as the authoritative payload source.

## Descriptors And Explicit Projection

`GetThreadAsync` and `ListThreadsAsync` return lightweight `ThreadDescriptor` values without reconstructing model history.

Full semantic reconstruction is intentionally explicit:

```csharp
var thread = await store.ProjectThreadAsync(
    sessionId,
    threadId,
    ThreadProjectionPurpose.ModelContext,
    cancellationToken);
```

A consumer that needs canonical events processes bounded batches and discards each raw batch after successful projection. Full conversation display does not require retaining every event object.

## Built-In Stores

`InMemorySessionStore` uses append-oriented per-thread segments and commit signals, so append cost follows the committed batch.

`FileSessionStore` uses a segmented layout:

```text
sessions/{sessionId}/
  session.meta.json
  threads/{threadId}/
    thread.descriptor.json
    journal.index
    journal/
      segment-00000000000000000001.events
      segment-00000000000000001025.events
```

The journal is canonical. The descriptor and index are derived and rebuildable. The file store detects incomplete final frames, rebuilds projections when required, and uses independent per-thread commit gates.

Applications configure `FileSessionStore` for filesystem-backed persistence or provide another `ISessionStore` implementation with the same journal guarantees.

`HPD-Agent.Stores.HpdBase` provides `HpdBaseSessionStore`, a restart-durable HPD Base implementation of the same journal and pending-delta contracts. It stores session metadata, thread records, event blocks, event identities, and progressive deltas through HPD Base collections.

SQLite, PostgreSQL, remote, and application-defined stores can implement the same contract with their native transactions, indexes, and notification mechanisms. No storage technology appears in event or HTTP semantics.

## Canonical Versus Process-Local Events

A thread-scoped projectable event published through the canonical thread publisher is durable by definition.

Truly ephemeral diagnostics use tracing, metrics, struct events, or an explicitly process-local event rail. Stateless agents may emit the same event types with `ThreadSequenceNumber == 0`, but those values are not committed and have no replay guarantee.

## Failure Rules

- Append failure publishes no canonical event.
- Expected-cursor conflicts are typed `ThreadAppendConflictException` failures.
- A cursor ahead of the journal head is a `ThreadCursorConflictException`.
- Deletion terminates observation with `ThreadDeletedException`.
- Unknown or corrupt canonical events fail at their position; consumers do not silently skip them.
- A consumer advances its cursor only after successful projection.

## Related Pages

- [Sessions, Threads, And Events](../../concepts/sessions-threads-and-events.md)
- [Hosted Lifecycle And Recovery](../hosting/hosted-lifecycle-and-recovery.md)
- [Thread History And Forking](thread-history-and-forking.md)
- [Serialization And Registration](../events/serialization-and-registration.md)
