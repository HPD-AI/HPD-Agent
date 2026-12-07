# Tool Harness Skill: Consolidated Notes

Working notes for a skill on building production-ready HPD Agent tool harnesses.
Sources: HPD-Agent docs plus framework source in `vendor/HPD-AI-Framework`.
Out of scope for now: `[AIFunction<TMetadata>]` and conditional functions.

---

## 1. What a tool harness is

A **public C# class** that groups related model-callable capabilities and is
registered on an agent in one call:

```csharp
var agent = new AgentConfig()
    .WithOpenAI("gpt-5-mini")
    .WithToolHarness<SupportToolHarness>();   // whole harness
//  .WithTool<SupportToolHarness>("lookup_ticket")  // or one function
```

- The harness is the unit of **registration, configuration, dependency injection
  and resource ownership**, not just a bag of tools.
- One harness instance is created **per agent**, when the runtime first builds that agent.
- The definition stores the harness by its **activation identity**
  (`Assembly:Namespace:Name`). `BuildAsync()` fails with `agent_harness_unknown`
  if that identity is not in the runtime's composition.

### What a harness can contain

| Attribute | Capability |
|---|---|
| `[AIFunction]` | Native method the model calls |
| `[Skill]` | Progressive capability: name/description first, instructions and children after activation |
| `[SubAgent]` | Hand work to another agent (permission required by default) |
| `[McpServer]` / `[OpenApi]` | Functions loaded from an MCP server or an OpenAPI spec |
| `[Workflow]` | Workflow exposed as a tool |

Modifiers: `[Collapse]` (class), `[CollapseFunction]` (method), `[RequiresPermission]`,
`[ToolHarnessMiddleware]`, `[ToolHarnessAgentResource]`.

### It is a compiled contract

The source generator (no reflection; Native AOT safe) emits, per harness:

- an entry in `ToolHarnessRegistry.All` with a direct activation delegate;
- for every function, a **closed JSON Schema and strict binder generated together**,
  so they cannot drift. Unknown fields, wrong casing, bad enum names and wrong
  union-branch fields are rejected **before the method body runs**;
- settings codecs, validators and per-run override types;
- dependency descriptors, middleware projections and collapse metadata.

The project that defines the harness **must reference the source generator**.
Missing generator, a non-public class, or no recognized capability shows up as
`ToolHarness '...' not found in ToolHarnessRegistry.All`.

---

## 2. Constructor rule

**Exactly one public constructor.** The implicit parameterless one counts, so
writing none is fine.

Why: the generator writes the creation code at build time:

```csharp
Activate: context => new global::MyApp.SupportToolHarness(<arg1>, <arg2>)
```

- One constructor means no ambiguity and no runtime constructor selection (AOT safe).
- The constructor's parameters **are** the harness's declared needs:
  - `IConfig<T>` / `IHarnessConfig<T>`: immutable settings contract;
  - any other type: a service resolved from DI or from `.UseDependency<T>(...)`.

| Diagnostic | Meaning |
|---|---|
| `HPDHIN009` | No public constructor |
| `HPDHIN010` | More than one public constructor |
| `HPDHIN011` | Constructor parameter cannot be supplied by generated activation |
| `HPDHIN012` | Invalid dependency default |

Ways around it: make helper constructors `private`/`internal`, or register a
prebuilt instance with `WithToolHarness(instance)`. Then `.Configure()` and
`.UseDependency()` are rejected, and the instance is process-local (never stored or serialized).

---

## 3. `[AIFunction]`: a tool

Put it on a public method of the harness. One method becomes one model-visible tool.

| Setting | Default | Meaning |
|---|---|---|
| `Name` | method name | Model-facing tool name |
| `Description` | none | Tool description (or `[AIDescription]` on the method) |
| `Kind` | `Function` | `Output`: calling the tool **ends the run**; the arguments are the structured result and the body never executes |
| `InvocationModePolicy` | `SynchronousOnly` | `SynchronousOnly` / `BackgroundOnly` (returns a launch receipt) / `ModelChoice` (the model picks per call via an `arguments` + `invocation.mode` envelope) |
| `InvocationModeHandling` | `Runtime` | `Runtime`: HPD registers background work. `ToolBody`: HPD resolves the mode and the method reads `context.ResolvedInvocationMode` itself |
| `Replay` | `Never` | `Idempotent`: safe to repeat. `WithRetry(...)` **only** retries functions that resolve to `Idempotent` |

### Runtime-only parameters (never in the schema)

- `FunctionExecutionContext`: events (`PublishAsync`), services, run config
  (`context.RunConfig.Context.Properties`), agent resources, invocation mode,
  bidirectional requests.
- `CancellationToken`.

### Attributes that stack on a function

- `[AIDescription("...")]` on parameters: argument guidance for the model.
- `[RequiresPermission(PermissionAuthority = "...", PermissionPolicy = typeof(...))]`:
  routes calls through permission middleware.
- `[CollapseFunction("summary", FunctionResult = "...")]`: hidden behind a container until expanded.

---

## 4. `[AIFunctionAction]`: a choice inside one tool

**Not a separate tool.** An action is one case of a closed union parameter on a
single `[AIFunction]`, and it can override that function's runtime policy.
Reference implementation: the Coding harness `debug` tool (about 40 operations, one tool).
Not covered in the docs yet.

### Shape

```csharp
// 1. Closed union, discriminated by "action"
[JsonPolymorphic(TypeDiscriminatorPropertyName = "action")]
[JsonDerivedType(typeof(LaunchDebugOperation), "launch")]
[JsonDerivedType(typeof(GetDebugStatusOperation), "getStatus")]
public abstract record DebugOperation;

// 2. One record per action; the attribute string == the discriminator
[AIFunctionAction("launch", Permission = PermissionRequirement.Required, PermissionAuthority = "debug/launch")]
public sealed record LaunchDebugOperation(DebugTarget Target, bool StopOnEntry = false) : DebugOperation;

[AIFunctionAction("getStatus", Permission = PermissionRequirement.Required, PermissionAuthority = "debug/inspection")]
public sealed record GetDebugStatusOperation(string DebugTreeId) : DebugOperation;

// 3. One function takes the union and dispatches
[AIFunction, RequiresPermission]
public Task<string> Debug(DebugOperation request, FunctionExecutionContext context, CancellationToken ct) => ...;
```

### Settings (all default to `Inherit` from the containing function)

| Setting | Values | Use |
|---|---|---|
| `InvocationModePolicy` | Inherit / SynchronousOnly / BackgroundOnly / ModelChoice | Background for slow actions only |
| `InvocationModeHandling` | Inherit / Runtime / ToolBody | Per-action handling |
| `Permission` | Inherit / Required / NotRequired | Let read-only actions skip approval |
| `PermissionAuthority` | string | Permission ID per action, e.g. `"debug/lifecycle"`; users approve per authority |
| `PermissionPolicy` | `Type` | Custom permission policy for this action |
| `Replay` | Inherit / Never / Idempotent | Retry inspections, never retry mutations |

### Compile-time rules (`HPD070`, permission errors `HPD071`)

- Only **one** union parameter whose cases are actions per function.
- Every case has **exactly one** `[AIFunctionAction]`, and its string **equals** the JSON discriminator.
- Discriminators are unique.
- Every action type deriving from the base must be listed in the union.
- The attribute goes only on union case types, never on a plain parameter type.
- `Kind = Output` functions cannot have actions.
- `NotRequired` cannot be combined with `PermissionAuthority`/`PermissionPolicy`.

### Choosing between them

| Situation | Use |
|---|---|
| A few distinct, simple operations | Separate `[AIFunction]` methods |
| A large family of operations on one resource | One `[AIFunction]` + action union (smaller tool list) |
| Operations in one family need different permission/background/retry behavior | Actions (this is what the overrides are for) |
| Typed final answer that ends the run | `Kind = ToolKind.Output` |

---

## 5. Shared runtime pieces (not per harness)

Set on `AgentRuntimeBuilder` and shared by every agent:
`WithPermissions()`, `WithSandbox(...)`, `WithServiceProvider(...)`, stores and secrets.
Resilience (`WithRetry`, `WithFunctionTimeout`) is configured on the agent definition.

---

## 6. `FunctionExecutionContext`: what a tool body can reach

Source: `HPD-Agent/Middleware/FunctionExecutionContext.cs` (+ `SubAgents/ChildClientResolution.cs`).
Add it as a method parameter; HPD fills it and hides it from the schema.
Asking for `HookContext`, `AgentContext`, `AgentLoopState`, `IEventCoordinator`,
`IEventFlowRegistry` or `ToolResultMetadata` directly is error `HPD020`.

**Design rule:** it is deliberately narrow. No `AgentContext`, `HookContext`,
`UpdateState`, or mutable session/thread. A tool *reads* state and *requests*
things; mutating loop state belongs to middleware.

### Identity: where am I?
`AgentName`, `ConversationId`, `SessionId`, `ThreadId`, `TraceId`, `ThreadExecutionId`,
`FunctionCallId`, `FunctionName`, `BatchId`, `ToolCallIndex`, `Invocation`
(all from the immutable `InvocationSnapshot`). Use them for logging, idempotency
keys, and correlating external work.

### How was I called?
- `InvocationMode` (`ResolvedFunctionInvocation`): effective `Mode`, `Policy`,
  `Handling`, model-`RequestedMode`, selected `Action`, validated action.
- `ResolvedInvocationMode`: `Synchronous` or `Background`; what a `ToolBody` function branches on.
- `ResolvedAction`: the action discriminator for an action-union function.

### Am I authorized? (defense in depth)
`Permission` (`FunctionExecutionPermission`):
- `IsRequired`, `IsApproved`, `Grant` (`FunctionPermissionGrant`)
- `DemandApproved()`, `DemandAuthority("debug/launch")`, `DemandPolicy(id)`: throw unless the grant matches.

Middleware already enforced permission before the body ran. Sensitive tools re-check
inside (the Coding `debug` tool checks the grant's call id, function and action).

### Configuration and run input
- `RunConfig` (`AgentRunConfig`): the caller's run settings, including
  `RunConfig.Context.Properties` for app data passed for one run.
- `ComponentConfig`: this harness's per-run config binding. The context implements
  `IConfigContext`, which is what `configuration.For(context)` reads.
- `SubAgentRunConfigs`: targeted config for subagents called during this input.

### Services and resources
- `Services`: the runtime's `IServiceProvider`.
- `GetAgentResource<T>()`: an agent-owned resource (`[ToolHarnessAgentResource]`).
  Shared across calls, disposed with the agent; **never dispose it yourself**.
- `RuntimeCapabilities`: registry of runtime features (`TryGet<T>`).
- `GetAgentRuntime()`: the `AgentRuntime` running this agent (null outside a runtime).
- `ResolveChildClientsAsync(agentId, requested, inheritance)`: borrow this agent's
  model clients for another runtime agent a tool runs (as subagents do).
- `ContentStore`: the content store (null in a background operation projection).

### Read agent state
- `Analyze(state => ...)`: read-only look at a loop-state snapshot (iteration,
  middleware state). No writes.

### Talk to the outside: events
- `PublishAsync(evt)`: durable when there is a session and thread (stored in
  thread history), otherwise live.
- `PublishLiveAsync(evt)`: live only, never stored (progress ticks).
- `TryPublishAsync(evt)`: returns `false` instead of throwing when no event coordinator is present.
- All three stamp trace, session, thread and execution ids automatically.
- `StructEvents`, `EventFlows`, `EventCoordinator`, `ThreadEvents`: lower-level hubs.
- The event type must be registered in the event codec, or publishing throws.

### Ask and wait: bidirectional requests
`RequestAsync<TRequest, TResponse>(request, cancellationToken, timeout?, onPublished?)`:
- sends a request event (clarification, approval, custom) and waits for the client's response;
- the request is committed durably when there is a session and thread;
- on timeout or cancel, a terminal `AgentRequestTerminatedEvent` is recorded;
- no timeout means wait as long as the execution lives; set one only if expiry is real policy.

### Long-running work: operations
- `StartOperationAsync(name, metadata, notification, work, ct)`: registers
  runtime-owned work and returns an `AgentOperationReceipt` immediately. `work`
  gets an operation id and a runtime-owned token, and returns `AgentOperationCompletion`.
  This is how `ToolBody` functions do background work.
- Only **one** operation per invocation; a second throws `tool_body_operation_already_committed`.
- Needs a session and thread: check `CanStartOperations` first.
- `ListOperations()`, `CancelOperationAsync(id)`.
- `AgentOperationNotificationPolicy` decides which transitions reach the model.

### Results side channel
- `ResultMetadata.Set(key, value)`: per-call data for middleware (`AfterFunctionAsync`
  sees it); not sent to the model.
- `Outputs.CreatePart(name, mediaType, sensitivity)`: capture large output (buffered
  or streamed) into the content store instead of inlining it. Ties into `[Offload]`
  and `ToolOutputConfig` (`MaxInlineResultBytes` defaults to 64 KiB). Covered later.

### Hidden from IntelliSense (avoid)
`GetParentChatClient()`, `GetParentEventCoordinator()`, `GetParentAgentMetadata()`,
`GetParentSessionStore()`, `GetParentAgentStore()`: plumbing for subagents and
framework code, not harness authors.

---

## 7. Events

**What they are:** every `AgentEvent` is a typed record in one ordered stream per
run. HPD streams events in order; each consumer (UI, TUI, SSE client, bot,
logger, workflow view, test) builds its own view from them. Events are the
runtime's only output language: text, tool calls, permissions, operations,
subagents, workflows.

Consumers subscribe on the runtime:
`runtime.Subscribe<TEvent>(handler)` (push) or an inbox (pull), scoped to all
events, one thread, or a thread hierarchy. Families (`[EventFamily("x")]` on an
abstract base) let a consumer subscribe to a whole group.

### What a harness gets for free (do not re-emit)
- **Tool lifecycle:** `ToolCallStartEvent`, `ToolCallArgsEvent`,
  `ToolCallResultEvent`, `ToolCallEndEvent`, all correlated by `CallId`.
- **Permission flow:** `PermissionRequestEvent` / `PermissionResolvedEvent` from
  permission middleware for `[RequiresPermission]` functions and actions.
- **Operations:** `AgentOperationRegistered/Transitioned/Notification*Event`
  when the tool uses `StartOperationAsync`.
- Retry, error and turn lifecycle events from middleware.

### What a harness adds: domain events
Things only the tool knows: records scanned, file edited, job started, stage reached.

```csharp
[EventFamily("acme.billing")]                       // optional family; name is the wire identity
public abstract record BillingEvent : AgentEvent;

[EventType("INVOICE_SYNC_PROGRESS")]                 // stable wire discriminator
public sealed record InvoiceSyncProgressEvent(int Synced, int Total) : BillingEvent;   // live-only

[DurableEvent]
[EventType("INVOICE_CREATED")]
public sealed record InvoiceCreatedEvent(string InvoiceId, decimal Amount) : BillingEvent; // journaled
```

Publish from the tool body: `context.PublishAsync(evt, ct)`.

### Durability: the main design decision
| | Live-only (default) | `[DurableEvent]` |
|---|---|---|
| Stored in thread journal | No (`ThreadSequenceNumber == 0`) | Yes, committed **before** subscribers see it |
| Replay, reconnect, fork | Lost | Replayed identically |
| Use for | progress, diagnostics, high-volume ticks | facts needed to rebuild UI/thread state, audit, idempotency |
| Cost | none | permanent schema; changing it changes stored history |

`[DurableEvent(Required = true)]` stops hosts demoting it to live-only
(`WithEventDurability(...)`). Use it only if your recovery depends on it.
Hot-path samples (audio frames, queue depth) use `StructEvents`, not `AgentEvent`.

Coding harness pattern: family `file` → durable `FILE_EDIT_APPLIED` /
`FILE_WRITE_APPLIED`; family `debug-session` → durable lifecycle events.

### Bidirectional (request/response) events
For a tool that must stop and ask (clarification, approval, host action):
- request: `AgentEvent, IAgentRequestEvent<TResponse>`; response: `AgentEvent, IAgentResponseEvent`;
  correlated by `RequestId`.
- tool calls `context.RequestAsync<TReq, TResp>(req, ct, timeout?)`.
- client answers with `RespondInputEvent` (in process) or hosted `/responses`.
- Do **not** create `FooApproved/Denied/Expired/Cancelled` events: put the decision on
  the response; `AgentRequestTerminatedEvent` covers unanswered requests.
- For permission, use `[RequiresPermission]` and the shared permission events,
  not a custom permission family.
- Coding example: `DEBUG_RUN_IN_TERMINAL_REQUEST` / `_RESPONSE` (both durable).

### Registration and composition (no runtime registration exists)
- The source generator discovers concrete, non-generic `AgentEvent` records.
- A harness **library** generates an event *module*
  (`<HpdAgentApplication>false</HpdAgentApplication>`); the consuming app's
  composition includes it. An event not in the selected composition throws on publish.
- Discriminator defaults to the type name in SCREAMING_SNAKE (`RetrievalProgressEvent` →
  `RETRIEVAL_PROGRESS`). Pin it with `[EventType]` so renames don't break clients and history.
- Generated TypeScript/Python/Go clients know the event types and families.

Diagnostics: `HPDAEVT005` (bad or duplicate discriminator), `HPDAEVT008`
(must derive from `AgentEvent` or a family), `HPD011` (generic event),
`HPD012` (abstract event, not registered).

### Rules for a production harness
1. Don't duplicate tool lifecycle events. Emit only domain facts and progress.
2. Default to live-only; make an event durable only if a client rebuilding state from history needs it.
3. Always `[EventType("...")]` and a family for a harness's event set: stable wire contract.
4. Treat durable event shape as a stored schema (add optional fields, don't change types).
5. Bounded payloads, no secrets (durable events are persisted and sent to clients).
6. `PublishLiveAsync` for chatty progress; `PublishAsync` for facts.
7. Test: subscribe before the run, assert by `CallId`, round-trip through `runtime.SessionStore.EventCodec`.

---

## Open questions

- **Description sources:** the Coding harness uses `System.ComponentModel.[Description]`
  and XML `<param>` docs on records instead of `[AIDescription]`. Confirm which the
  generator accepts and pick one for the skill.
- **`ToolBody` handling:** only documented in enum comments; needs a worked example.

## Still to cover

- Settings: `IConfig<T>`, `IConfigValidator`, `[RunOverridable]`, per-run config.
- Dependencies: DI vs `.UseDependency`, library defaults, disposal ownership.
- Agent-owned resources and harness middleware.
- Content outputs / offload in depth (`Outputs`, `[Offload]`, `ToolOutputConfig`).
- Client tools.
- Permissions and sandboxing in depth.
- Collapse and keeping the tool surface small.
- AOT and the full diagnostics list.
- Testing a harness.
