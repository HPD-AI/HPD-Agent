# Threads know only threads

This pre-1.0 change makes a thread's record hold only its relations to other threads: the thread it
was forked from, and the thread that created it. Agent and subagent facts live with the agent: in
the parent's registry and its `SubAgentInvocation*` events. It is breaking; there are no aliases.

**Stores written before this change cannot be read after it.** Thread events no longer accept the
removed fields, so clear file, in-memory, and HPD Base session stores.

```csharp
var descriptor = await store.GetThreadAsync(childThread);
var parent = descriptor?.Parent;                    // the thread that created it, or null

var children = await agent.SessionStore.GetSubAgentsAsync(parentThread) ?? [];
var agentId = children.Single(c => c.ChildThread == childThread).ChildAgentId;
```

## Removed

| Before | After |
| --- | --- |
| `ThreadKind` (`MainAgent`, `SubAgent`, `FrameworkInternal`), `Thread.Kind`, `ThreadDescriptor.Kind` | Removed. A thread that another thread created has a parent |
| `ThreadVisibility`, `Thread.Visibility`, `ThreadListRequest.IncludeHidden` | Removed. Every thread is listed; an application that hides child threads filters on the parent |
| `Thread.SubAgentName`, `SubAgentStatus`, `InvocationId`, `SubAgentSourceKind`, `ParentToolCallId`, `ContextPolicy` | Removed. The parent's `SubAgentChildReference` holds the role, agent, invocation, tool call, and context; executions hold status |
| `ThreadDescriptor.RuntimeChild`, `ThreadRuntimeChildDescriptor` | `ThreadDescriptor.Parent` (`ThreadKey?`) |
| `ThreadCreatedEvent` and `ThreadUpdatedEvent` kind, visibility, and subagent fields | Removed; the events keep `ParentSessionId` and `ParentThreadId` |
| Metadata keys such as `kind`, `visibility`, `subAgentName`, and `parentThreadId` changed what a thread was | Thread metadata is application data; HPD reads and writes none of it |
| Subagent creation wrote `kind`, `subAgentId`, `subAgentName`, `visibility`, `createdBy`, and other keys into the child thread's metadata | The child thread records only its parent |
| `SubAgent.Metadata` and the `metadata` parameter of `SubAgent.FromConfig`, `FromAgentId`, and `FromParent` | Removed |
| Multi-agent conversations wrote `kind`, `nodeId`, `agentId`, `agentName`, `workflowName`, and `createdBy` into thread metadata | Removed |
| Multi-agent conversations wrote `kind`, `workspaceKind`, `workflowName`, `workflowExecutionId`, `conversationMode`, `rootThreadId`, `threadPrefix`, and `createdBy` into session metadata | Removed. Session metadata belongs to the application |
| A fork wrote `forkOperationId`, `forkSourceSessionId`, `forkSourceThreadId`, and `forkRequestFingerprint` into the target's metadata and refused application metadata with those names (`thread_fork_reserved_metadata_key`) | Removed. The fork operation is recorded in the creation event's typed `Preparation`, which the thread keeps after the fork commits |
| `SubAgentParentOperationEvent.ParentAgentId` | Removed. The `Parent` tool reads the parent's agent from the parent's operation record |
| The fork graph grouped only visible main-agent threads | Every forked thread is a branch, including a child thread |
| `ThreadForkGraph.BuildVisibleForkGroups` | `BuildForkGroups` |
| `ThreadDto.Kind`, `Visibility`, and subagent fields; `ThreadRuntimeChildDto`; `ThreadGraphDto.RuntimeChildren` | `ThreadDto.ParentSessionId` and `ParentThreadId`; the graph is threads and fork groups |
| TUI `AgentTuiThreadInfo` kind and subagent fields; `AgentTuiThreadGraph.RuntimeChildren`; `AgentTuiThreadRuntimeChild` | `AgentTuiThreadInfo.ParentSessionId` and `ParentThreadId` |
| Headless UI `isSubAgentThread`, `isMainAgentThread`, `isHiddenThread`, `isVisibleThread`, `getThreadKindLabel`, runtime-child selectors, `RuntimeChildGroups`, `ThreadBranchNavigator.getRuntimeChildScope`, `runtimeChildren`, `hasRuntimeChildren` | `ThreadBranchNavigationSnapshot.children`: the threads the current thread created |

## Routes

Every runtime route names the thread and only the thread. An agent is an argument of an action:
input names the agent that runs it in its body, and an input that names none runs the default
agent.

| Before | After |
| --- | --- |
| `POST /agents/{agentId}/sessions/{s}/threads/{t}/inputs` | `POST /sessions/{s}/threads/{t}/inputs`; the input's `agentId` (or `StreamTextRequest.AgentId`) names the agent |
| `POST /agents/{agentId}/sessions/{s}/threads/{t}/fork` | `POST /sessions/{s}/threads/{t}/fork`; optional `ForkThreadRequest.AgentId` picks whose fork defaults apply |
| `POST /agents/{agentId}/sessions/{s}/threads/{t}/context-usage` | `POST /sessions/{s}/threads/{t}/context-usage`; usage is a fact about the thread and names no agent |
| `GET /sessions/{s}/threads/{t}/subagents`, `IAgentThreadService.ListSubAgentsAsync`, `SubAgentDto` | Removed. List the session's threads and keep those whose `parentThreadId` is the thread |
| `IAgentStreamingService.SubmitInputAsync(agentId, …)`, `EstimateContextUsageAsync(agentId, …)`, `ApplyRouteScope(…, agentId, …)` | No agent parameter; the input carries its agent |
| `IAgentThreadService.ForkThreadAsync(agentId, …)` | No agent parameter; the request carries it |

## Renamed

| Before | After |
| --- | --- |
| `SubAgentActivity`, returned by `agent.Executions.GetActivityAsync` | `ThreadActivity`; it describes any thread |
| `409 ThreadExecutionOwnershipMismatch` on cancel | `409 ThreadExecutionNotActive` |

## Clients

| Before | After |
| --- | --- |
| TypeScript `thread.subagents()` | Removed; filter `thread.graph()` threads by `parentThreadId` |
| TypeScript `thread.contextUsage({ agentId })` | `thread.contextUsage()` |
| TypeScript `client.agents.defaultId()` | Removed; the runtime runs its default agent when input names none |
| TUI `ListSubAgentsAsync` and `AgentTuiSubAgentInfo` | `ListChildThreadsAsync` and `AgentTuiChildThreadInfo`: the threads the current thread created, with the agent and status of each one's latest execution |
