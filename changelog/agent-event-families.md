# Agent events are grouped into families

This pre-1.0 change is breaking; there are no aliases.

Before, most events derived directly from `AgentEvent`. After, most derive from
a family base, so one subscription receives a whole kind of activity.
Discriminators, payloads, and durability are unchanged.

| Before | After |
|---|---|
| `AssistantAudioEvent` | Removed with `HPD-Agent.Audio`. `HPD-Agent.Voice` has `AgentSpeechOutputEvent` (spoken replies) and `AgentCallEvent` (calls); `AssistantAudioDeltaEvent` stays a plain `AgentEvent` |
| `ExecuteCommandEvent` | `AgentCommandEvent` |
| `FileMutationAppliedEvent` | `AgentFileEvent` |
| `LanguageServerEvent` | `AgentLanguageServerEvent` |
| `DebugLifecycleEvent`, `DebugProjectionEvent`, `DebugProgressEvent` | `AgentDebugSessionEvent`, `AgentDebugStateEvent`, `AgentDebugProgressEvent`; `IDebugEvent` matches all three |

A subscription to `DebugProjectionEvent` also received progress events;
`AgentDebugStateEvent` does not.

Each family has a name, declared with `[EventFamily]`, that appears in the
event catalog, OpenAPI (`x-hpd-event-family`), and generated TypeScript,
Python, Go, and C# clients. An event may no longer derive from an abstract
class that is not a family (`HPDAEVT008`). The event composition digest changes,
so regenerate clients.
