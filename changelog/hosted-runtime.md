# Hosted runtime

This pre-1.0 change makes an ASP.NET Core host run one `Agent` per profile, built from the same builder recipe a console app uses. It is breaking; there are no aliases.

```csharp
builder.Services.AddHPDAgent(definition, agent => agent
    .WithFileSessionStore(".hpd-data/sessions")
    .WithAgentStore(".hpd-data/agents")
    .WithPermissions()
    .WithToolHarness<CodingToolHarness>());

app.MapHPDAgent();
```

A hosted service builds the agent when the host starts and disposes it when the host stops, so middleware start and stop hooks run once per process. The one agent serves every session and thread: different threads run concurrently, and one thread runs one input at a time. `HPDAgentHost` is the per-profile handle in DI; `host.Agent` is the runtime.

Definitions over HTTP include code-owned definitions (the default agent and harness subagents) as read-only, with `source` and `isEditable`; their timestamps are null.

## Removed and changed

| Before | After |
| --- | --- |
| `AddHPDAgentHost(name, options => …)` | `AddHPDAgent(name, definition, agent => …, transport)` |
| `AddHPDAgentHostFromConfigFile`, `AddHPDAgentHostFromConfiguration` | `AddHPDAgentFromFile`, `AddHPDAgentFromConfiguration` |
| `MapHPDAgentHostApi` | `MapHPDAgent` |
| `HPDAgentHostOptions` (`SessionStorePath`, `SessionStore`, `AgentStore`, `ContentStore`, `PersistAfterTurn`, `DefaultAgent*`, `ConfigureEachAgentBuilder`, `AgentIdleTimeout`) | Stores and recipe go in the builder callback; `HPDAgentHostTransportOptions` keeps `AllowRecursiveThreadDelete` and `ValidationLimits` |
| `IAgentFactory` | Removed; the builder callback is the recipe for every agent |
| `AgentManager`, `SessionManager`, `IAgentRuntimeResolver` in DI | `HPDAgentHost`; agents resolve through the runtime |
| A hosted runtime per agent and thread, evicted when idle | One runtime per profile, for the host's lifetime |
| The default agent was seeded into the agent store at startup | It is code-owned and read-only; it is not stored |
| Definition DTO timestamps were always set | `createdAt`/`updatedAt` are null for code-owned definitions; DTOs add `source` and `isEditable` |
| `Agent.DeleteThreadAsync(sessionId, threadId)` refused threads with children | `DeleteThreadAsync(sessionId, threadId, recursive)` deletes a subtree under the session lock and refuses a live execution |
| `Agent.InspectCapabilitiesAsync()` only | Also `InspectCapabilitiesAsync(agentId)` for any agent the runtime knows |
| Bots took `SessionManager` and `AgentManager`; `TryAddPlatformSessionMapper<TConfig>(resolveAgentId)` | Bots take `HPDAgentHost`; `TryAddPlatformSessionMapper()` |
| One `Agent` processed one input at a time across all threads | One input at a time per thread; threads run concurrently |
