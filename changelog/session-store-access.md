# Session store access

This pre-1.0 change gives session and thread data one access path: the session store's extensions, reached through `agent.SessionStore`. It is breaking; there are no aliases.

```csharp
var store = agent.SessionStore;
var sessions = await store.SearchSessionsAsync(new SessionSearch { Metadata = { ["user"] = "u-123" } });
await store.UpdateSessionAsync(sessionId, new Dictionary<string, object?> { ["title"] = "Q3" });
await store.UpdateThreadAsync(sessionId, "main", name: "final", tags: ["keep"]);
```

The same extensions work on a store without an agent. Hosting's session and thread endpoints call them, so search and update behave identically in a console app and over HTTP.

## Removed and changed

| Before | After |
| --- | --- |
| `agent.ListSessionsAsync()` returned session ids | `agent.SessionStore.SearchSessionsAsync()` returns sessions, most recent first, with metadata filter and paging |
| Session search, session update, and thread update existed only in hosting services | `SearchSessionsAsync`, `UpdateSessionAsync`, `UpdateThreadAsync` store extensions |
