# Thread graph in the runtime

This pre-1.0 change gives branch navigation one rule. `agent.GetThreadGraphAsync(sessionId)` returns a session's threads and fork groups, and the hosted thread-graph route and the TUI both use it. It is breaking; there are no aliases.

```csharp
var graph = await agent.GetThreadGraphAsync(sessionId);
var groups = graph?.ForkGroups ?? [];
```

Before, the hosted route grouped forks with its own copy of the rule. A fork of a fork that branched at a message both shared could appear under a different thread over HTTP than in the TUI, and every hosted member got the same choice index. Both now come from the runtime rule.

## Added

| API | Purpose |
| --- | --- |
| `agent.GetThreadGraphAsync(sessionId)` | The session's thread descriptors and fork groups; null when the session does not exist |
| `ThreadGraph` | `Threads` and `ForkGroups` |

## Removed and changed

| Before | After |
| --- | --- |
| `ThreadForkGraph.BuildVisibleForkGroups(threads)` was public | `ThreadForkGraph` is internal; call `GetThreadGraphAsync` |
| `ThreadForkGroupMember.Thread` was a `Thread` | It is a `ThreadDescriptor` |
| A fork's `inputMessageId` metadata could place its branch control | The control goes on the first user message at or after the fork point |
| Forks in a group were ordered by when each thread was projected, so the TUI could list them out of order | They are ordered by when each fork was created, then by id |
| Hosted `forkGroups` used Hosting's own grouping and gave every member the group's choice index, with `choiceMessageId` always null | Hosted `forkGroups` follow the runtime rule. Each member's `choiceMessageId` and `choiceMessageIndex` come from that member's messages |
