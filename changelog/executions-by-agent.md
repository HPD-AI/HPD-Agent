# Executions by agent

This pre-1.0 change adds a lookup of where an agent has run: its executions across sessions, newest first. A thread still has no agent of its own; the agent is a filter on runs. It is breaking for custom session stores, which implement one new member.

```csharp
var runs = await agent.Executions.QueryAsync(new ThreadExecutionQuery("planner", SessionId: null, MaxCount: 50));
```

```typescript
const runs = await client.agents.executions('planner', { limit: 50 });
```

## Added

| API | Purpose |
| --- | --- |
| `agent.Executions.QueryAsync(ThreadExecutionQuery)` | One agent's executions across the store, newest first, as `ThreadExecution` values |
| `ThreadExecutionQuery(AgentId, SessionId, MaxCount)` | The agent, optionally one session, and the most executions to return |
| `ISessionStore.ListExecutionStartsAsync(query)` | One agent's `ThreadExecutionStart` rows, newest first, without reading journals |
| `ThreadExecutionStart` | The execution, agent, thread, and start time a store records with each `ThreadExecutionStartedEvent` |
| `GET /executions?agentId=&sessionId=&limit=` | The hosted lookup, operation `QueryExecutions` |
| `IAgentThreadExecutionService.QueryExecutionsAsync` | The hosted service method behind the route |
| TypeScript `client.agents.executions(agentId, { sessionId, limit })` | The client facade |

## Stores

| Store | Change |
| --- | --- |
| In-memory | Keeps the rows with each thread's journal |
| File | Keeps the rows in each thread's derived descriptor; the descriptor version is now 3, so older descriptors rebuild from the journal on first read |
| HPD Base | Writes rows to the `hpd.agent.thread-execution-starts` collection in the same batch as the append, and deletes them with the thread |
| Custom `ISessionStore` | Implement `ListExecutionStartsAsync` |

## Studio

The agent page lists the sessions and threads the agent has run on, with each thread's run count and latest status, instead of every session in the store. Opening a thread shows its chat and the runs on it, by every agent.
