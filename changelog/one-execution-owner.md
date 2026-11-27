# One execution owner

This pre-1.0 change gives thread execution ownership one authority: the session store's `IThreadExecutionController`. It is breaking; there are no aliases.

Hosted input acquires the thread from the controller when it is submitted, so the `409 ThreadExecutionActive` response and the returned `ThreadExecutionId` come from the same owner that standalone runs, subagents, goals, and parent questions use. A hosted execution is now visible to all of them.

When an execution finishes, the runtime ends every request it left unanswered with `AgentRequestTerminatedEvent` (`Abandoned`), in standalone apps as well as hosted ones. `ThreadExecutionStartedEvent` and `ThreadExecutionFinishedEvent` are published live as well as committed, so `agent.Subscribe(...)` receives them.

## Removed and changed

| Before | After |
| --- | --- |
| `SessionManager.TryReserveThreadExecution`, `ActivateThreadExecution`, `ReleaseThreadExecution`, `ReleaseActiveThreadExecution`, `GetActiveThreadExecution`, `PauseThreadPromotion`, `TryResumeThreadPromotion`, `IsThreadPromotionPaused` | Removed; read and acquire through `ThreadExecutionControllerRegistry.For(store)` |
| `ThreadExecutionState.Ownership` and `ThreadExecutionOwnership` | Removed; an execution in the controller is active |
| Hosted executions were invisible to the controller, so goals, subagent activity, and parent questions could miss them | Every execution is in the controller |
| Abandoned requests were terminated only by hosting | The runtime terminates them for every execution |
| Execution start and finish events were committed without live publication outside hosting | They are published live everywhere |
| `ThreadExecutionLease` and `ActiveThreadExecutionLookup` had no start time | Both carry `StartedAt` |
