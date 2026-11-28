# The runtime composes, it does not lock

This pre-1.0 change removes every check that refused work because a thread "belonged" to an agent or a parent. A run is an agent, a session, and a thread; threads belong to no agent, and the only guard is one execution per thread. It is breaking; there are no aliases.

A subagent is an agent with a parent. The parent and child have tools to talk to each other, and the runtime creates the child's thread on first invoke, seeded by its `ContextPolicy`. Nothing else about a subagent is special.

```csharp
// Message a subagent directly: just agent + thread.
await agent.RunAsync(new UserMessagesInputEvent
{
    AgentId = "coding/worker", SessionId = sessionId, ThreadId = childThreadId, Messages = [message]
});

// A fork copies into a new thread id.
await agent.ForkThreadAsync(sessionId, "main", "alt", fromMessageId);
```

Declaring subagents in a harness does not change.

## Removed and changed

| Before | After |
| --- | --- |
| `AgentRunOptions.SubAgent` / `Controller`, `SubAgentRoute`, `SubAgentRouteException`, and `POST …/subagents/{localId}/inputs` | Removed. Send input to the subagent's agent and thread like any agent |
| The parent's tools refused a child whose thread kind, role name, or parent tool-call id didn't match, or that it didn't create (`subagent_route_mismatch`, `subagent_controller_grant_required`) | The parent acts on any child its history names. A child whose thread was deleted reports `subagent_thread_missing` |
| Controller grants, `SubAgentControllerGrantedEvent`, and the hidden authority threads | Removed |
| Registry tombstones: `SubAgentChildTombstone`, `SubAgentAvailableChild`, `SubAgentRegistryEntry`, `SubAgentChildAvailability`, and the detach, remap, unavailable, and seed events | Removed. `GetSubAgentsAsync` returns `SubAgentChildReference` values |
| `SubAgentListItem.Availability` and `Reason`; `SubAgentDto.Availability` and `Reason` | Removed |
| The child's `Parent` tool worked only on runs its parent started (`SubAgentExecutionControllerEvent`) | It works on every run of the child thread, using the parent thread recorded when the thread was created. `SubAgentParentOperationEvent` records only which parent operation a background run belongs to |
| Only the recorded controller could answer a parent question (`TargetMismatch`) | Whoever holds the question can answer it |
| `GetLastExecutingAgentIdAsync` guessed a thread's agent from its last run | Removed |
| `SubAgentForkPolicy` (Detach, Share, ForkDirectChildren), `SubAgentForkOptions`, `AgentConfig.DefaultSubAgentForkOptions`, `ThreadForkOptions.SubAgents`, and `ForkThreadRequest.subAgents` | Removed. A fork copies the thread's events, including the children its history names |
| `ThreadForkResult.SubAgentPolicy` and `Children`; fork statuses `ChildrenPreparing` and `ParentPreparing` | Removed |
| Hosted answers, cancels, and client tool results refused with `409 ActiveExecutionAgentMismatch` or `ActiveRuntimeUnavailable` when the route named another agent | The runtime sends control input to the agent running the named execution |
| `POST /agents/{agentId}/sessions/{sessionId}/threads` | `POST /sessions/{sessionId}/threads`. TypeScript `threads.create(input)` and the TUI's `CreateThreadAsync(sessionId, …)` take no agent |
| `SubAgentContextPolicy.Isolated` and the model-facing `context: "isolated"`, which put a child thread in a new session | Removed. A child thread is always created in its parent's session, as `Fresh` or `Handoff` |
| `ISessionStore.TryPrepareSessionAsync`, `Session.Preparation`, `SessionPreparationDescriptor`, and `SessionPreparationResult`, used only to stage forked children's sessions | Removed |
