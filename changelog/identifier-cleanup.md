# Identifier cleanup

Each identifier now means one thing. Ids that duplicated another id are gone, ids that named several different things are split, and events nothing ever emitted are removed. This is a breaking change: C# code that used an old name stops compiling, hosted clients see new JSON field names, and threads stored before this change are not migrated.

## Renamed

| Before | After | Where |
| --- | --- | --- |
| `PermissionId` | `RequestId` | `PermissionRequestEvent`, `PermissionResponseEvent`, `PermissionResolvedEvent`, `PermissionEvaluatedEvent` |
| `FunctionCallId` | `CallId` | Tool and function events, `BeforeFunctionContext`, `AfterFunctionContext`, `FunctionExecutionContext`, `MiddlewareStateChangedEvent` |
| `Thread.ParentSessionId`, `Thread.ParentThreadId` | `Thread.ParentThread` (`ThreadKey?`) | `Thread`, `ThreadCreatedEvent`, `ThreadUpdatedEvent`, `ThreadDto` |
| `ThreadForkOptions.OperationId`, `ThreadForkResult.OperationId` | `ForkId` | Thread forks, including the hosted fork request and result |
| `OperationId` | `ProviderAttemptId` | `AgentTurnFinishedEvent`, `ProviderOperationUsageEvent`, `ProviderUsageMeasurement`, `ProviderOperationAttempt` |
| `LogicalOperationId` | `ProviderRequestId` | The same provider usage types |
| `AgentLoopState.RunId` | `MessageTurnId` | Middleware state |

`RequestId` is now the one correlation key for every request: permissions, questions and client tools all carry it, so `IRequestCorrelatedEvent.RequestId` covers them all.

## Removed

- `ConversationId` from `MessageTurnStartedEvent`, `MessageTurnFinishedEvent`, `MessageTurnErrorEvent`, `PlanUpdatedEvent`, `AgentContext`, `HookContext`, `FunctionInvocationSnapshot` and `TurnEvaluationContext`. Use `SessionId` and `ThreadId`. Microsoft.Extensions.AI's `ChatOptions.ConversationId` (a provider's server-side conversation) is unrelated and unchanged.
- `BatchId` from `ToolInvocationInfo`, `BeforeParallelBatchContext`, `FunctionExecutionContext`, `MiddlewareStateSnapshotEvent` and `MiddlewareStateChangedEvent`.
- `NestedAgentInvokedEvent`, `DocumentProcessedEvent`, `InternalMessagePreparedEvent`, `RequestEventProcessedEvent` and the agent's `EventDroppedEvent`, which nothing emitted, and the `agent.document_processing*`, `agent.nested_agent_calls` and `agent.nesting.depth` metrics they fed.
- `AgentOperationNotification.SourceThreadExecutionId`, `ReplayArtifactId` and `ReplayRunId`.
- The `agent.conversation_id` span tag.

## Changed

- **Turn grouping.** Content and turn events carry `MessageTurnId`: text, reasoning, user message, tool call and content-added events, plus the three message-turn events. Group a turn's content by `MessageTurnId`; `EventFlowId` no longer carries the turn.
- **Plan mode keeps one plan per thread.** `PlanModePersistentStateData` has `Plan`, `HasActivePlan`, `WithPlan(plan)` and `WithoutPlan()`. `GetPlan(conversationId)`, `GetActivePlans()` and `WithCompletedPlansCleared()` are removed.
- **Agents need an id.** Building an agent without `RuntimeOptions.AgentId` throws. `AgentExecutionAddress` is `(AgentId, ThreadKey Thread)` and uses the agent's id, never its display name.

## Migrating

```csharp
// Permissions
request.PermissionId            -> request.RequestId
new PermissionResponseEvent(PermissionId: ...) -> new PermissionResponseEvent(RequestId: ...)
// or, for allow/deny prompts:
request.Answer(approved: true)

// Tool calls
context.FunctionCallId          -> context.CallId

// Conversation
context.ConversationId          -> context.SessionId / context.ThreadId

// Parent thread
thread.ParentSessionId / thread.ParentThreadId -> thread.ParentThread?.SessionId / ?.ThreadId

// Forks
new ThreadForkOptions { OperationId = "fork-1" } -> new ThreadForkOptions { ForkId = "fork-1" }

// Provider usage
attempt.OperationId / attempt.LogicalOperationId -> attempt.ProviderAttemptId / attempt.ProviderRequestId

// Turn grouping
evt.EventFlowId                 -> textDelta.MessageTurnId
```

Hosted JSON changes the same way: `permissionId` → `requestId`, `parentSessionId` + `parentThreadId` → `parentThread: { sessionId, threadId }`, fork `operationId` → `forkId`, `operationId`/`logicalOperationId` on usage → `providerAttemptId`/`providerRequestId`, and `conversationId` is gone. The generated TypeScript client and `@hpd-research/hpd-agent-headless-ui` follow; headless-ui's `approve` and `deny` take a `requestId`, and its projection types drop `conversationId`.
