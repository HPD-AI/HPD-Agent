# Agent runtime lifetime

This pre-1.0 change ties the agent runtime to the `Agent` object and gives every run a session. It is breaking; there are no aliases.

## Build starts, dispose stops

`BuildAsync()` starts the runtime and disposing the agent stops it. Middleware `BeforeStartAsync`/`AfterStartedAsync` run once during the build, and `BeforeStopAsync`/`AfterStoppedAsync` run once during disposal. Background work, operations, and runtime-owned subagent features are available for the agent's whole lifetime.

Disposal bounds its graceful drain with `AgentConfig.Shutdown.GracefulDrainTimeout`; work still running after that is cancelled, and a caller awaiting an interrupted run observes `OperationCanceledException`.

## Every run has a session

A run without `sessionId` creates an ordinary session with its main thread. `AgentTurnResult.SessionId` and `ThreadId` identify it:

```csharp
var first = await agent.RunAsync("Draft a release note.");
await agent.RunAsync("Make it shorter.", sessionId: first.SessionId);
```

A run that names a session but no thread runs on the session's only thread, or on a created main thread when it has none; more than one thread is ambiguous and fails. A run on attached `Session`/`Thread` objects saves them to the agent's session store if they are missing, so the run is owned and visible like any other.

## Runtime run configuration

`AgentBuilder.WithRuntimeRunConfig(runConfig)` sets the run configuration the runtime uses for work it starts itself, such as goal continuations and background operation notifications.

## Removed and changed

| Before | After |
| --- | --- |
| `agent.StartAsync(runConfig)`, `agent.StopAsync()`, `agent.IsRunning` (public) | Internal; `BuildAsync()` starts and disposal stops |
| `StartAsync(runConfig)` supplied the runtime run configuration | `AgentBuilder.WithRuntimeRunConfig(runConfig)` |
| Runs on attached `Session`/`Thread` objects could stay outside the store | Admission saves missing ones to the agent's session store |
| Goals on agents that were never started skipped continuation (`runtime_not_started`) | The runtime is always running, so the continuation policy decides |
| Session-less runs wrote to a private per-agent journal (`ephemeral:{agentId}`) | They create a session in the agent's session store |
| Start-hook failures surfaced from `StartAsync()` | They surface from `BuildAsync()`, which disposes the agent |
| `MessageTurnFinishedEvent` committed to a thread took the iteration and termination reason from the caller's tracking (termination reason was dropped) | It keeps the final loop state, including changes made by after-turn middleware |
| The distributed response cache keyed on whole messages, so messages with thread identities never matched | It keys on role, author, and contents |
