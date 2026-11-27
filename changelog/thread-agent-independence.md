# Threads are not bound to an agent

This pre-1.0 change removes the agent a thread used to record when it was created. It is breaking; there are no aliases, and journals written before it fail to load.

A thread is a conversation path. Each run chooses its agent: a run that names an `agentId` uses that agent, and a run that names none uses the runtime's default agent. To continue with the agent that last ran on a thread, read it from the journal and pass it on:

```csharp
var agentId = await store.GetLastExecutingAgentIdAsync(sessionId, threadId);
await agent.RunAsync(message, sessionId, threadId, agentId: agentId);
```

## Removed and changed

| Before | After |
| --- | --- |
| `THREAD_CREATED` and `THREAD_UPDATED` carried `defaultAgentId` | Removed. Both events reject unknown fields, so a journal that still has the field fails to load with a `JsonException` |
| `Thread.DefaultAgentId`, `ThreadDescriptor.DefaultAgent`, `ThreadDefaultAgentBinding`, and the `defaultAgentId` parameter of `store.CreateThreadAsync` | Removed |
| A run without an `agentId` used the thread's default agent | It uses the runtime's default agent |
| `CreateSessionRequest.AgentId` | Removed; the hosted `main` thread is created without an agent |
| `ThreadDto.DefaultAgentId` and `ThreadRuntimeChildDto.DefaultAgentId` | Removed; `ThreadRuntimeChildDto.SubAgentId` names the agent a delegation ran |
| Subagent child threads had `defaultAgentId` metadata | The metadata key is `subAgentId` |
| Nothing marked the default agent in a definition listing | `AgentDefinitionInfo.IsDefault` and the hosted `isDefault` field |
| TypeScript: `client.sessions.create({ agentId, ... })`, and a thread handle took its agent from the thread | `client.sessions.create(input, { agentId })` or `thread.withAgent(agentId)`; a handle without an agent uses the definition with `isDefault: true` |
