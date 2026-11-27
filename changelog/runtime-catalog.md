# Runtime catalog

This pre-1.0 change lets one `Agent` run every agent it knows: its own definition, harness subagents, and stored definitions. Each one is built from its own definition plus the runtime's shared parts. It is breaking; there are no aliases.

## Any agent answers a turn

```csharp
var first = await agent.RunAsync("Fix the failing test.");
await agent.RunAsync("Review that change.", sessionId: first.SessionId, agentId: "reviewer");
```

`RunAsync` takes `agentId` after `threadId`. Input events already carry `AgentId`; an input naming another agent runs on that agent, in the same stores, under the same execution owner per thread. An unknown id fails with `KeyNotFoundException`.

## Definitions

`agent.Definitions` lists, gets, creates, updates, and deletes definitions. Code-owned definitions (the builder's agent and `FromConfig`/`FromParent` harness subagents) are read-only and their ids are reserved (`definition_id_reserved`). Changing a stored definition takes effect on the next run.

## Subagents in a plain app

Subagents and `continue` always run through the agent's runtime. A subagent gets the builder's middleware, including `WithPermissions()` and `WithSandbox(...)`, as the same shared instances, so a console app enforces the same permissions and sandbox in children as a hosted app.

## Removed and changed

| Before | After |
| --- | --- |
| Harness `FromConfig`/`FromParent` subagents were written to the agent store at build | They are code-owned and kept in memory; nothing is written |
| A standalone subagent was built from its stored config, stores, and services only, without the builder's permissions, sandbox, or middleware, and disposed after each call | It is built from its definition plus the runtime's shared parts and middleware, cached, and disposed with the runtime |
| `continue` needed a hosted runtime resolver | It works in any app |
| Builder middleware applied to the agent that built it | It applies to every agent the runtime runs, as one shared instance whose start and stop hooks run once |
| `PermissionMiddleware` was bound to one agent id when built | It takes the agent id from the calling agent |
| An unscoped `agent.Subscribe(...)` saw only that agent's own events | It sees every agent in the runtime |
| `RunAsync(message, sessionId, threadId, runConfig, …)` | `RunAsync(message, sessionId, threadId, agentId, runConfig, …)` |
| `AgentDefinitionMaterializer` and the `definition already exists with different authoritative content` failure | Removed |
