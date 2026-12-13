# Hosted Endpoints

This reference lists the ASP.NET Core hosted runtime endpoints at contract level. Routes are relative to the route group prefix configured by `MapHPDAgent(...)`. Created-resource `Location` headers include the mapped route prefix.

Endpoint examples use DTO names and status families. Event payload fields are delegated to [Events](events.md), because exhaustive event schemas should be generated from source rather than hand-authored.

## Scope Rules

A run is `agentId + sessionId + threadId`, and the three are independent. Routes follow that:

- session and thread routes name the session and thread, never an agent
- input names the agent that runs it in its body, and fork names the agent whose fork defaults
  apply in its body; either one left out uses the runtime's default agent
- agent definitions, code and stored, and their capabilities live under `/agents`
- what the runtime can run agents with lives under `/composition`

## Mapping Surfaces

`MapHPDAgent(...)` maps the complete surface. Its `HPDAgentEndpointOptions` overload sets a
`RoutePrefix` and turns individual surfaces off with flags such as `MapAgents`, `MapComposition`,
`MapCapabilities`, `MapClientToolProviders`, `MapContent`, or `MapStreaming`; each is on by default. Applications can instead map separate
groups:

| Mapper | Surface |
| --- | --- |
| `MapHPDAgentRuntimeApi(...)` | sessions, threads, executions, agent capabilities, composition, content, streaming, runtime state, responses, and the runtime-extension catalog |
| `MapHPDAgentClientToolProvidersApi()` | client-tool provider inspection and development attachment |
| `MapHPDAgentAdministrationApi(...)` | agent definitions and runtime-extension schema management; select either with `HPDAgentAdministrationEndpointOptions` |

Each mapper returns a `RouteGroupBuilder`, so runtime and administration routes can receive
different ASP.NET Core authorization policies:

```csharp
var hpd = app.MapGroup("/hpd");

hpd.MapHPDAgentRuntimeApi("assistant")
   .RequireAuthorization("AgentUser");

hpd.MapGroup("/admin")
   .MapHPDAgentAdministrationApi("assistant")
   .RequireAuthorization("AgentAdmin");
```

The client-tool connection included by `MapHPDAgentClientToolProvidersApi()` and the full
composite is not authorized by an `IClientToolProviderConnectionAuthorizer`. Production gateways
should map `MapAuthorizedHPDClientToolProviderConnection(...)` instead.

## Sessions

| Method | Route | Body | Success | Common failures |
| --- | --- | --- | --- | --- |
| `POST` | `/sessions` | `CreateSessionRequest?` | `201 SessionDto` | `400` validation problem |
| `GET` | `/sessions` | none | `200 List<SessionDto>` | `400` |
| `POST` | `/sessions/search` | `SearchSessionsRequest?` | `200 List<SessionDto>` | `400` |
| `GET` | `/sessions/{sessionId}` | none | `200 SessionDto` | `404`, `400` |
| `PATCH` | `/sessions/{sessionId}` | `UpdateSessionRequest` | `200 SessionDto` | `404`, `400` |
| `DELETE` | `/sessions/{sessionId}` | none | `204` | `404`, `400` |

`CreateSessionRequest` has optional `sessionId` and metadata. Missing session ids are generated.
Creating a session through the hosted API also creates its first thread, with a generated id.
`SessionDto` carries it as `firstThreadId`, so the `201` response of `POST /sessions` names the
thread to send input to. Routes still name the thread in the path. Threads are not bound to an
agent: each input route names the agent that runs it.

`firstThreadId` is set once and never changes. The first thread is not protected and can be
deleted; `firstThreadId` then names a thread that no longer exists, and in-process callers that
omit the thread get `AmbiguousThreadException`. It is `null` for a session stored without a first
thread, such as one stored before the field existed. A session can remain valid with zero threads
after its last thread is deleted.

`SearchSessionsRequest` filters by exact stringified metadata value and supports offset and limit. `UpdateSessionRequest` merges metadata and removes keys whose values are null.

## Threads

| Method | Route | Body | Success | Common failures |
| --- | --- | --- | --- | --- |
| `GET` | `/sessions/{sessionId}/threads` | none | `200 List<ThreadDto>` | `404`, `400` |
| `GET` | `/sessions/{sessionId}/thread-graph` | none | `200 ThreadGraphDto` | `404`, `400` |
| `GET` | `/sessions/{sessionId}/threads/{threadId}` | none | `200 ThreadDto` | `404`, `400` |
| `POST` | `/sessions/{sessionId}/threads` | `CreateThreadRequest` | `201 ThreadDto` | `404`, `409`, `400` |
| `POST` | `/sessions/{sessionId}/threads/{threadId}/fork` | `ForkThreadRequest` (optional `agentId`) | `201 ThreadForkResultDto` | `404`, `400` |
| `PATCH` | `/sessions/{sessionId}/threads/{threadId}` | `UpdateThreadRequest` | `200 ThreadDto` | `404`, `400` |
| `DELETE` | `/sessions/{sessionId}/threads/{threadId}?recursive=false` | none | `204` | `404`, `409`, `400` |

`ForkThreadRequest` has `newThreadId`, `fromMessageId`, optional display metadata, tags, metadata, and an optional polymorphic `compaction` override. The override may inherit configured fork compaction, disable it, or apply an explicit `CompactionSpecification`. Its `agentId` names the agent whose fork defaults apply; omitted, the default agent's apply, and a runtime without a default agent returns `400 AgentIdRequired`.

`fromMessageId` is optional. A string forks through that committed message; `null` creates a root
fork before any messages. The first thread is deletable like any other thread. Deleting a thread with
children returns a validation error unless `recursive=true`, and recursive deletion also requires
server configuration that allows it.

`ThreadGraphDto` returns full thread descriptors and fork groups. A thread another thread created
carries that thread as `parentThread`, an object with `sessionId` and `threadId`.

## Thread Executions

| Method | Route | Body | Success | Common failures |
| --- | --- | --- | --- | --- |
| `GET` | `/executions?agentId=&sessionId=&limit=` | none | `200 List<ThreadExecutionDto>` | `400` |
| `GET` | `/sessions/{sessionId}/threads/{threadId}/executions` | none | `200 List<ThreadExecutionDto>` | `404`, `400` |
| `GET` | `/sessions/{sessionId}/threads/{threadId}/executions/{threadExecutionId}` | none | `200 ThreadExecutionDto` | `404`, `400` |
| `POST` | `/sessions/{sessionId}/threads/{threadId}/executions/{threadExecutionId}/cancel` | none | `200` cancellation result | `404`, `409`, `400` |

`GET /executions` lists one agent's executions across sessions, newest first. `agentId` is
required; `sessionId` limits the list to one session; `limit` caps how many come back and must be
positive. The agent is a filter on runs, not a route segment: a thread has no agent of its own.

`ThreadExecutionDto` carries `threadExecutionId`, `agentId`, `sessionId`, `threadId`, `status`,
`startedAt`, `finishedAt`, `error`, `operations`, and `models`: the distinct `{ providerKey, modelId }`
pairs the run called, in the order it first used them. Either field is null when the client did not
report it.

Projected execution status values are `active`, `succeeded`, `failed`, `cancelled`, and recovery-only `interrupted`.

Only one active hosted thread execution is allowed for a given `sessionId + threadId`. The session
store's execution controller owns it. A `UserMessagesInputEvent` sent to a busy thread joins the
running turn (`joined`, with the running `threadExecutionId`) or waits and starts the next turn
(`queued`, with the `activeThreadExecutionId` it waits behind); it never names a `threadExecutionId`.
Other work on a busy thread is `queued` too and runs after the active turn.

The dedicated `cancel` route targets one exact runtime-owned execution and waits for its terminal
fact. Messages that joined the cancelled turn before it read them are answered in one follow-up turn.

## Agent Definitions

| Method | Route | Body | Success | Common failures |
| --- | --- | --- | --- | --- |
| `POST` | `/agents` | `CreateAgentRequest` | `201 AgentDefinitionDto` | `400`, `409` |
| `GET` | `/agents` | none | `200 List<AgentDefinitionDto>` | `400` |
| `GET` | `/agents/{agentId}` | none | `200 AgentDefinitionDto` | `404`, `400` |
| `PATCH` | `/agents/{agentId}` | `UpdateAgentRequest` | `200 AgentDefinitionDto` | `404`, `409`, `400` |
| `DELETE` | `/agents/{agentId}` | none | `204` | `404`, `409`, `400` |
| `GET` | `/agents/{agentId}/capabilities` | none | `200 AgentCapabilitiesDto` | `404`, `500 agent_build_failed` |

Each route is the `runtime.Agents` read or write of the same name; the capability route is
`runtime.InspectCapabilitiesAsync(agentId)`, which builds the agent on first use. The definition
routes are mapped by `MapHPDAgentAdministrationApi(...)`; the capability route by
`MapHPDAgentRuntimeApi(...)`.

`AgentDefinitionDto` carries `id`, `source` (`Code` or `Stored`), `config` (the definition's
portable part; the agent's name is `config.name`), `processLocal` (one `{ path, kind, description,
details }` entry per process-local part of a code agent; empty for a stored agent), `isDefault`,
and `isEditable`, plus `createdAt` and `updatedAt` (stored agents), `owner` (code agents:
`runtime` or the declaring harness capability), and `metadata`. The list returns full definitions,
code agents first.

`CreateAgentRequest` requires `agentId` and `config`, with optional `metadata`. `UpdateAgentRequest`
is a patch: omitted sections stay unchanged, `metadata` replaces the metadata, and `clearMetadata:
true` clears it. Create and update validate the definition against the runtime's validation limits
(`WithDefinitionValidationLimits(...)`) and against the runtime's composition. A refused definition
returns a `400` validation problem whose errors are keyed by code, each message naming its
definition path (for example `'toolHarnesses[0].name'`):

| Key | Meaning |
| --- | --- |
| `agent_provider_unknown` | `clients.{family}.provider.key` names no provider of the composition |
| `agent_provider_family_unsupported` | The provider does not implement the family |
| `agent_harness_unknown` | `toolHarnesses[i].name` is not the exact activation identity of a harness of the composition |
| `agent_harness_function_unknown` | `toolHarnesses[i].functions[j]` is not declared by the harness |
| `agent_middleware_unknown` | `middlewares[i].name` names no middleware of the composition |
| `agent_definition_process_local` | The definition carries a process-local part (in-process only; such members do not deserialize) |
| `config` | Errors without a code, such as shape errors and validation limits |

Conflicts return `409` problems with a `code` extension:

| `code` | When |
| --- | --- |
| `agent_definition_read_only` | `POST`, `PATCH`, or `DELETE` names a code agent's id |
| `agent_definition_exists` | `POST` names an id the agent store already has |
| `agent_definition_changed` | The stored agent changed between the read and the write of a `PATCH` |

An updated stored agent takes effect on its next run.

Each `AddHPDAgentRuntime(...)` registration hosts one runtime with one agent store. Its code agents
are the ones its recipe registers with `AddAgent(...)`, and its default agent is one of them; the
registration name is not an agent id. A runtime whose recipe registers no code agent lists only its
stored agents and has no default agent. Code agents are never written to the agent store. Runtime requests resolve
code and stored agents only and never synthesize, persist, or recreate one.

## Composition

| Method | Route | Success | Operation id |
| --- | --- | --- | --- |
| `GET` | `/composition/providers` | `200 List<ProviderDescriptorDto>` | `ListCompositionProviders` |
| `GET` | `/composition/harnesses` | `200 List<ToolHarnessDescriptorDto>` | `ListCompositionHarnesses` |
| `GET` | `/composition/middleware` | `200 List<MiddlewareDescriptorDto>` | `ListCompositionMiddleware` |
| `GET` | `/composition/events` | `200 EventCatalogDto` | `GetCompositionEvents` |
| `GET` | `/composition/inputs` | `200 InputCatalogDto` | `GetCompositionInputs` |

Each route is the `runtime.Composition` read of the same name: what the runtime was built with.
Reading it builds no agent and reads no storage. The routes carry the OpenAPI tag `Composition`.

| DTO | Fields |
| --- | --- |
| `ProviderDescriptorDto` | `key`, `displayName`, `aliases`, `families` (enum names such as `Chat`), `documentationUri`, `secretNames`, `models` |
| `ProviderModelDescriptorDto` | `id`, `displayName`, `modelFamily`, `contextWindow`, `maxInputTokens`, `maxOutputTokens`, `inputModalities`, `outputModalities`, `supportsReasoning`, `supportsToolCalls`, `supportsAttachments`, `releaseDate`, `status` |
| `ToolHarnessDescriptorDto` | `identity` (the exact activation identity a definition names), `name`, `description`, `inheritedHarnessIdentities`, `functions` (`name`, `description`, `requiresApproval`), `configType` |
| `MiddlewareDescriptorDto` | `identity`, `name`, `configType`, `keepsSessionState`, `keepsThreadState` |
| `EventCatalogDto` | `events` (`discriminator`, `contractName`, `durability` as an enum name such as `Durable`, `moduleId`, `contractDigest`) and `digest` |
| `InputCatalogDto` | `inputs` (`discriminator`, `contractName`, `moduleId`, `isPublic`) and `digest` |

A provider's `models` is empty unless the runtime was built with a model catalog
(`WithProviderModelCatalog(...)` or `WithModelsDev(...)`). The event and input catalogs are the
runtime's own composition, so a runtime with its own event composition reports its own. Clients
compare `digest` with the digest they were generated against before decoding events.

## Content

| Method | Route | Body | Success | Common failures |
| --- | --- | --- | --- | --- |
| `POST` | `/sessions/{sessionId}/threads/{threadId}/content` | `multipart/form-data`, field `file` | `201 ContentDto` | `404`, `400` |
| `GET` | `/sessions/{sessionId}/threads/{threadId}/content` | none | `200 List<ContentDto>` | `404`, `400` |
| `GET` | `/sessions/{sessionId}/threads/{threadId}/content/{contentId}` | none | binary file | `404`, `400` |
| `DELETE` | `/sessions/{sessionId}/threads/{threadId}/content/{contentId}` | none | `204` | `404`, `400` |

Default hosted content storage is in-memory. Do not assume durability unless the recipe configures durable content storage, for example with `WithFileSessionStore(...)` or `WithContentStore(...)`.

## Streaming And Responses

| Method | Route | Body or protocol | Success | Common failures |
| --- | --- | --- | --- | --- |
| `POST` | `/sessions/{sessionId}/threads/{threadId}/inputs` | `StreamTextRequest` or input event envelope, each with optional `agentId` | `202 InputSubmissionDto` | `400`, `404`, `500` |
| `GET` | `/sessions/{sessionId}/threads/{threadId}/state` | none | `200 ThreadRuntimeStateDto` | `404` |
| `GET` | `/sessions/{sessionId}/threads/{threadId}/events?after={cursor}&hierarchy={hierarchy}` | SSE | catch-up then live `text/event-stream` | `404` before headers, cursor conflict after headers |
| `POST` | `/sessions/{sessionId}/threads/{threadId}/context-usage` | `ContextUsageRequest` | `200 ThreadContextUsage` | `404`, `400`, `500` |
| `POST` | `/sessions/{sessionId}/threads/{threadId}/responses` | serialized `AgentEvent` envelope implementing `IAgentResponseEvent` | `200 AgentRespondResult` | `404`, `409`, `400` |

`ThreadRuntimeStateDto` contains `observedCursor`, the backend-owned `activeExecution`, and durable answerable `pendingRequests` owned by that exact thread execution. It does not contain event history. Query a child thread directly for its pending requests. `InputSubmissionDto` contains the input's `admission`, tagged by `type` (`started`, `interrupted`, `joined`, `queued`, `rejected`, `duplicate` or `noExecution`) with its execution ids and `startedAt`, and `result` for a control, which completes within the request. Read `/state` for the thread's active execution.

SSE sends committed events after the requested applied cursor, catches up to the current head, and remains open for future commits. Every canonical frame has `id:` set to the cursor after it: the event's `ThreadSequenceNumber` while only the anchor thread has a position, otherwise an opaque token with a position per thread (`hierarchy=ThreadAndDescendants` replays descendant threads too). A malformed cursor returns `400`. Each frame has `event: agent-event` for catch-up or `event: live-agent-event` for live deliveries, and the exact serialized event in `data:`. The server accepts `Last-Event-ID` when `after` is absent; comment heartbeats keep quiet streams alive. HTTP clients post any serialized `AgentEvent` envelope implementing `IAgentResponseEvent` to the single `/responses` route. Ordinary response races are typed `200` results rather than HTTP conflicts.

`/inputs` is the only semantic-input mutation route. Every input gets the same checks: an input
type reserved for the runtime returns `400 InternalInput`, an input type the runtime does not run returns `400 UnsupportedInput`, and a missing session, thread, or named
agent returns `404`. The input's `agentId` selects the answering
agent on the hosted runtime: a code agent, a code-owned subagent, or a stored definition. An input
that names no agent runs on the default agent; a runtime without one returns `400 AgentIdRequired`.
An unknown `agentId` returns `404`. A `UserMessagesInputEvent` is admitted as `started` with a newly
assigned execution id, `joined` with the running execution id when it joined the running turn, or
`queued` behind a turn it cannot join. A message that names a `threadExecutionId` returns
`400 ThreadExecutionIdNotAllowed`. Other work is `started`, or `queued` on a busy thread. An input that repeats a `clientInputId` the session already received is `duplicate` and does not run. A control,
such as a client tool result, is admitted as `noExecution`, and its `result` is a `control` result
whose `disposition` is `accepted`, or `no_active_execution` when its operation has already ended. Cancellation uses the
dedicated execution `cancel` route. See [Hosted Lifecycle And Recovery](../guides/hosting/hosted-lifecycle-and-recovery.md).

`context-usage` estimates the scoped thread's current input-token pressure against the supplied `runConfig`, including model context-window metadata when the client has it. It does not start a thread execution and does not compact history.

## Workflows

The workflow routes are mapped separately with `MapHPDWorkflowApi()`:

| Method | Route | Body | Success |
| --- | --- | --- | --- |
| `GET` | `/workflows` | none | `200` list of definitions |
| `GET` | `/workflows/{workflowId}` | none | `200` definition |
| `POST` | `/workflows` | `id`, `config`, optional `description`, `metadata` | `201` |
| `PATCH` | `/workflows/{workflowId}` | `config`, optional `expectedRevision` | `200` |
| `DELETE` | `/workflows/{workflowId}` | none | `204` |
| `POST` | `/workflows/{workflowId}/runs` | `input`, optional `sessionId`, `queued`, `dueAt`, `runConfigs`; `Idempotency-Key` header | `202` |
| `GET` | `/sessions/{sessionId}/workflow-runs` | none | `200` list of runs |
| `GET` | `/sessions/{sessionId}/workflow-runs/{runId}` | none | `200` state and result |
| `POST` | `/workflow-runs/{runId}/resume` | none | `202` |
| `POST` | `/workflow-runs/{runId}/cancel` | none | `204` |

See [Hosting Workflows](../guides/hosting/workflows-aspnet.md).

## Concurrency

Thread executions and thread operation locks are separate:

- thread execution ownership allows one active execution per `sessionId + threadId`
- thread operation locks protect exclusive thread mutations such as deletion
- middleware responses require an active thread runtime but are not thread executions
