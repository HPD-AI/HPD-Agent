# Threads and forks are created whole

This pre-1.0 change lets the runtime create a thread or a fork with its name, description, tags, and metadata in one write. Before, Hosting and the TUI created the thread first and renamed it in a second write, so a fork briefly existed without its name. It is breaking; there are no aliases.

```csharp
await agent.CreateThreadAsync(
    sessionId, "side", name: "Side", description: "A side conversation",
    tags: ["draft"], metadata: new Dictionary<string, object?> { ["topic"] = "q3" });

await agent.ForkThreadAsync(sessionId, "main", "alt", fromMessageId,
    new ThreadForkOptions { Name = "Alternative", Description = "Another plan", Tags = ["idea"] });
```

## Added

| API | Purpose |
| --- | --- |
| `description`, `tags`, and `metadata` on `Agent.CreateThreadAsync` | Written with the new thread |
| `ThreadForkOptions.Name`, `Description`, and `Tags` | Written with the fork target. They are part of the fork request, so retrying an operation id with a different name throws `thread_fork_operation_payload_conflict` |
| `ThreadExistsException` | Thrown by `Agent.CreateThreadAsync` and `ISessionStore.CreateThreadAsync` for a thread id the session already has |

## Removed and changed

| Before | After |
| --- | --- |
| `Agent.CreateThreadAsync(sessionId, threadId, name, cancellationToken)` | `cancellationToken` follows `metadata`; pass it by name |
| `InvalidOperationException` for a taken thread id | `ThreadExistsException` |
| `Agent.CreateSessionAsync` left the `main` thread unnamed | The `main` thread is named `main`, as hosted sessions already were |
| Hosted fork wrote the fork, then a `THREAD_UPDATED` with its name, description, and tags | The fork's `THREAD_CREATED` carries them |
| Hosted thread create checked for a taken id, then wrote, so two creates could race | It returns `409` when the runtime throws `ThreadExistsException` |
| Hosted session and thread create wrote to the session store directly | They call `Agent.CreateSessionAsync` and `Agent.CreateThreadAsync` |
