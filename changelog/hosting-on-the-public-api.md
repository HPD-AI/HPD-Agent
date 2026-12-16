# Hosting on the public API

This pre-1.0 change makes `HPD-Agent.Hosting` and `HPD-Agent.AspNetCore` use only the public API of `HPD-Agent`; neither sees the framework's internals. What hosting needed is now part of `Agent`, so a console app can do everything an HTTP host does. It is breaking; there are no aliases.

## Added

| API | Purpose |
| --- | --- |
| `agent.Executions.GetActiveAsync(thread)` | The thread's live execution |
| `agent.Executions.GetStateAsync(thread)` | The thread's journal head and live execution. Executions interrupted without a live owner, such as by a restart, are finished as failed first |
| `agent.Executions.GetActivityAsync(thread)` | The latest execution's status, report, and pending requests, such as a subagent's |
| `agent.Content.UploadAsync`, `ListAsync`, `DownloadAsync`, `DeleteAsync` | Thread content, scoped by `ThreadKey` |
| `agent.Subscribe(anchor, hierarchy, options)` | Pull form that yields each event with its thread route (`AgentEventDelivery`). `Subscribe<TEvent>(…)` yields events only |
| `AgentRunOptions.Controller` | Runs an input on a subagent's child thread on behalf of a controlling thread. The runtime admits it only for the child's parent or a thread holding a controller grant |
| `AgentInputEvent.GetRoutingClass(type)` and `AgentInputRoutingClass` | Whether an input is work, a session control, or a control of the active execution |
| `store.GetSubAgentsAsync(parent)` | A thread's subagents |
| `store.ReadThreadDeliveriesAsync(thread, range)` | Replays a thread's journal with each event's route, the same `AgentEventDelivery` a routed `Subscribe` inbox yields, so a reader can replay history and then switch to live events |

## Changed

| Before | After |
| --- | --- |
| `ForkThreadAsync` did not lock the session | It takes the session lock, so forks and deletes in one session run one at a time. `ThreadForkOptions.AgentId` picks the agent whose settings supply fork defaults |
| `store.CreateThreadAsync(sessionId, threadId, name)` | Also takes `description`, `tags`, and `metadata`, written in one `THREAD_CREATED` event |
| Hosted session creation with an existing id overwrote it | It is a validation error |
| `GET /storage`, `HPDAgentStorageInfo`, and the registry's `GetStorage()` | Removed; the builder already declares which stores an agent uses |
| Nothing copied a definition publicly | `AgentConfig.Clone()` copies a definition's serializable data (`Clone()` is removed: see [One Definition Per Setting](one-definition-per-setting.md)) |
| Hosting recovered interrupted executions only for the route's agent | `GetStateAsync` recovers every agent's interrupted executions on the thread |

A subagent is an agent with a parent: input to one is `RunAsync` on its child thread with `AgentId` set to the subagent and `Controller` set to the parent thread. There is no separate subagent API.

## Sandbox sessions

Building an agent no longer creates its sandbox session. The first message turn creates it and later turns reuse it, so `BuildAsync` does not boot a VM or container, and building succeeds on machines that cannot run the sandbox. A sandbox that cannot start fails at the first turn.
