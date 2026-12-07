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

**Exactly one public constructor.** Writing no constructor at all is allowed: C# then adds a
public parameterless one, which is that one constructor. Any of these forms is fine:

```csharp
// No constructor written: C# supplies a public parameterless one.
public sealed class WeatherTools { ... }

// Primary constructor (C# 12): the recommended form for settings and services.
public sealed class WeatherTools(IConfig<WeatherConfig> config, IWeatherClient client) { ... }

// Classic constructor.
public sealed class WeatherTools
{
    public WeatherTools(IConfig<WeatherConfig> config, IWeatherClient client) { ... }
}
```

A primary constructor **is** the one public constructor, so adding another
`public` constructor next to it is `HPDHIN010`. Extra constructors must be `private`/`internal`.

Why one: the generator writes the creation code at build time:

```csharp
Activate: context => new global::MyApp.WeatherTools(<arg1>, <arg2>)
```

- One constructor means no ambiguity and no runtime constructor selection (AOT safe).
- The constructor's parameters **are** the harness's declared needs:
  - `IConfig<T>`: immutable settings contract
    (`IHarnessConfig<T>` is the old name; two doc pages still use it);
  - any other type: a service resolved from DI or from `.UseDependency<T>(...)`.

| Diagnostic | Meaning |
|---|---|
| `HPDHIN009` | Constructors exist but none is public (e.g. only `private`/`internal` ones). **Not** "no constructor written": that class has the implicit public one and is fine. |
| `HPDHIN010` | More than one public constructor |
| `HPDHIN011` | Constructor parameter cannot be supplied by generated activation |
| `HPDHIN012` | Invalid dependency default |

Opting out: register a prebuilt instance with `WithToolHarness(instance)`. Then the
constructor rules don't apply, `.Configure()` and `.UseDependency()` are rejected,
and the instance is process-local (never stored or serialized).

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

### `InvocationModeHandling`: who does the background work

Only matters when the resolved mode is **Background** (`BackgroundOnly`, or
`ModelChoice` where the model picked background). With `SynchronousOnly` both are identical.
Sources: `Tools/HPD-AIFunctionFactory.cs` (`InvokeRawAsync`), `Tools/FunctionInvocationRuntime.cs`,
`Agent/FunctionExecutionCore.cs`.

**`Runtime` (default): HPD runs your whole method in the background.**
```text
model calls tool (background) → HPD registers an operation (AgentLocalOperationScheduler)
→ tool result = launch receipt, returned immediately
→ your method runs later inside the operation; its return value is the completion
```
Your method is written as if synchronous and doesn't know it's in the background.
Best for: "this whole call is slow" (build an index, run a report).

**`ToolBody`: HPD decides the mode, then calls your method normally; you handle it.**
```csharp
[AIFunction(
    InvocationModePolicy = AgentInvocationModePolicy.ModelChoice,
    InvocationModeHandling = AgentInvocationModeHandling.ToolBody)]
public async Task<string> Deploy(string service, FunctionExecutionContext context, CancellationToken ct)
{
    var plan = await ValidateAndPlanAsync(service, ct);      // fast part, always inline
    if (context.ResolvedInvocationMode == AgentInvocationMode.Background)
    {
        var receipt = await context.StartOperationAsync(
            "Deploy", new Dictionary<string, string> { ["service"] = service },
            new AgentOperationNotificationPolicy { IncludeTerminal = true },
            async (operationId, token) =>
            {
                await RolloutAsync(plan, token);
                return new AgentOperationCompletion(Summary: $"Deployed {service}.");
            }, ct);
        return $"Deploy of {service} validated; rollout running as {receipt.OperationId}.";
    }
    await RolloutAsync(plan, ct);
    return $"Deployed {service}.";
}
```
- Body runs immediately; it chooses what goes into the background, the operation name,
  metadata, notification policy and the result text.
- At most **one** `StartOperationAsync` per call (`tool_body_operation_already_committed`).
- If the body throws after committing the operation, the operation still exists and
  HPD records the failure against it; a retried call with identical arguments replays the
  committed outcome instead of starting a second operation.
- If you ignore `ResolvedInvocationMode`, background silently becomes synchronous.
- Best for: validate first and fail fast inline, only part of the work is slow, you own a
  long-lived resource (process, remote job), or the result should describe the started work.
  HPD itself uses `ToolBody` for subagents, workflows, MCP tasks and client tools.

Actions can override per action (`AIFunctionActionInvocationModeHandling.Inherit/Runtime/ToolBody`).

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
  or streamed) into the content store instead of inlining it. Ties into `[Offload]`;
  see section 8.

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

## 8. Large tool output: inline budget and `[Offload]`

Sources: `HPD-Agent/Tools/TOOL_OUTPUTS.md` (not in the docs site), `Content/ToolOutputContracts.cs`,
`Content/ContentRuntime.cs`, `Content/ContentToolHarness.cs`, generator `FunctionCapability.GetOffloadPaths`.

> **Ignored for the skill:** the `MaxInlineResultBytes` inline budget (64 KiB, `FailClosed`
> → `tool_output_too_large`). It is planned for removal, so the skill does not teach it.

### How offload works
1. The tool returns a **typed result object** (a record). Offload needs one JSON result,
   so a `string` return cannot offload.
2. Mark the big members with `[Offload]` (public properties or fields, nested
   objects included). The generator records their JSON paths at compile time.
3. After the method returns, HPD serializes the result, pulls every marked value
   out, and writes them together as **one immutable bundle** to the session's content store
   (SHA-256 digests per part and bundle).
4. Each marked value in the result is replaced by a `ContentReference`
   (id, version, digest, size, media type, sensitivity, lifetime, parts, source call).
   Unmarked properties stay inline. A null marked property stays null.
5. Events: `ToolOutputProjectedEvent`, `ContentCaptureFinalizedEvent` (per capture),
   `ToolOutputProjectionFailedEvent`.
6. The model reads the content later through the built-in **`Content` tool**
   (actions `list`, `stat`, `read` with line/byte ranges and continuation).
   It is registered automatically when `ContentRetrievalEnabled` is true (the default).

Retrying the same result reuses the same bundle (stable name from session, thread,
call id, function, result type and digest).

### Two ways to fill an offloaded member

```csharp
// A: plain value; media type inferred: string → text/plain,
//    byte[]/Stream/ReadOnlyMemory<byte> → application/octet-stream, else application/json
public sealed record ReportResult
{
    public required string Summary { get; init; }          // inline: what the model reads first
    public required int RowCount { get; init; }            // inline
    [Offload] public required IReadOnlyList<Row> Rows { get; init; }   // stored
}

// B: capture built up while working (named part, explicit media type)
public sealed record CommandResult
{
    public required string Summary { get; init; }
    [Offload] public ContentCapturePart? Stdout { get; init; }
}

var stdout = context.Outputs.CreatePart("stdout", "text/plain");
await stdout.WriteAsync(bytes, ct);
return new CommandResult { Summary = "exit 0, 12k lines", Stdout = stdout };
```

`ContentCapturePart` buffers in memory (a `MemoryStream`), so it does not save memory;
it gives a named part with a chosen media type and sensitivity.
Coding harness `execute_command` uses B for `Stdout`, `Stderr`, `CombinedOutput`.

### Sensitivity
| Level | Model can read body? |
|---|---|
| `Public` | yes |
| `Internal` (default) | yes |
| `Restricted` | **no**: `stat` shows metadata, `read` refuses; reference is `InternalOnly` |

A bundle takes the strictest part's sensitivity. There is no way yet to let the model
read `Restricted` content. Sensitivity is a disclosure label, not authorization.

### Requirements and failure modes
- Needs an active **session and thread** and a **content store**; otherwise
  `content_store_unavailable`. The runtime defaults to `InMemoryContentStore`
  (lost on restart → `Lifetime = Ephemeral`); use `WithContentStore(...)`
  (e.g. `LocalFileContentStore`) for `SessionLifetimeAcrossRestart`.
- Content is owned by the thread; a direct fork can read its source's content.
  Deleting the session deletes its content.
- Errors (`tool_output_projection_failed`, `content_write_failed`,
  `content_bundle_publish_failed`) become a bounded error result under `FailClosed`.
- Session content is a conversational sidecar, **not** a system of record.
  Real artifacts (reports, audit evidence) belong in application storage.

### Configuration
Agent level (`AgentConfig.ToolOutputs`):
`Enabled` (honor `[Offload]`), `FailureMode` (what happens when offload fails),
`ContentRetrievalEnabled` (registers the `Content` tool), `RetrievalLimits`
(per call: 50 list results, 64 KiB read; per turn: 256 KiB, 8 reads, 8 lists).
Per run: `AgentRunConfig.ToolOutputs` (`ToolOutputRunPolicy`, nullable overrides).

### Rules for a production harness
1. Design results as records: small inline summary + `[Offload]` bulk.
2. Put what the model needs to decide its next step inline (counts, status,
   top few items); offload the evidence.
3. Mark sensitive bulk `Restricted`; never put secrets in inline fields.
4. Tell the model in the description/instructions that large data comes back as a
   reference readable with the `Content` tool.
5. Use a persistent content store in production if references must survive restarts.

---

## 9. Configuration, dependencies and resources

Three different things a harness needs; each has its own channel:

| Need | Channel | Lifetime | Stored in definition? |
|---|---|---|---|
| Behavior settings (limits, endpoints, modes) | `IConfig<T>` | Agent defaults + per-run patch | Yes (JSON/YAML) |
| Services (clients, repositories) | Other constructor parameters | Borrowed or HPD-owned (see below) | No |
| Secrets (API keys) | `ISecretResolver` parameter, resolved at call time | Runtime | Only the secret *name* |
| Shared state across runs (registries, dispatchers, pools) | `[ToolHarnessAgentResource]` | One per built agent | No |
| Per-input scoped services | `context.Services` | One accepted input | No |

Sources: `guides/tools/configure-a-tool-harness.md`, `configure-a-harness-per-run.md`,
`inject-harness-dependencies.md`, `guides/middleware/tool-harness-middleware.md`,
`Tools/ToolHarnessActivation.cs`, `ToolHarnessConstructionAnalyzer.cs`, `Tools/HarnessConfiguration.cs`.

### 9.1 Settings: `IConfig<T>`

```csharp
public sealed record SearchConfig : IConfigValidator
{
    [RunOverridable] public int MaxResults { get; init; } = 10;     // per-run patchable
    public string Endpoint { get; init; } = "https://search.example"; // construction-only

    public void Validate()
    {
        if (MaxResults is < 1 or > 50)
            throw new AgentRunConfigurationException(
                "SearchSettingsInvalid", "config.maxResults", "MaxResults must be 1-50.");
    }
}

public sealed class SearchHarness(IConfig<SearchConfig> config, ISearchClient client)
{
    [AIFunction]
    public Task<string> Search(string query, FunctionExecutionContext context, CancellationToken ct)
    {
        var settings = config.For(context);        // effective for this run; read once
        return client.SearchAsync(query, settings.MaxResults, settings.Endpoint, ct);
    }
}
```

`IConfig<T>` API: `AgentDefaults` (construction value, use where no run exists),
`For(context)` (effective for this run), `Middleware<TConfig>(context, identity)`.

**Settings type rules** (generator-enforced, `HPDCFG001`):
- a record with a public parameterless constructor and public `init` properties; defaults
  on the properties **are** the library defaults;
- allowed: strings, numbers, `decimal`, bools, enums, `TimeSpan`, `DateTime(Offset)`, `Guid`,
  `JsonElement`, nested immutable records, `ImmutableArray<T>`, `ImmutableDictionary<string, T>`;
- rejected: `required` properties, arrays, mutable collections, arbitrary objects;
- **no secrets in settings**: they serialize into the stored definition.

**Ways to set it, in precedence order**
1. library defaults (property initializers)
2. agent document (YAML/JSON `toolHarnesses[].config`, harness named `Assembly:Namespace:Name`): patches defaults
3. `WithToolHarness<T>(o => o.Configure(new SearchConfig { ... }))`: complete value, replaces document
4. per run: `runConfig.Harnesses.For<SearchHarness>().Override(new SearchConfigOverrides { MaxResults = 5 })`
   (generated type; omitted = keep), or YAML `harnesses[].config`. Only `[RunOverridable]` fields;
   others fail with `HarnessRunOverrideNotSupported`. `resets: [/maxResults]` restores the **library** default.

Per-run patch rules: omitted keeps, value replaces, nested object patches,
collections replace whole. Unknown/duplicate/wrong-case fields fail. No string→number coercion.
Subagents: parent overrides are **not** forwarded; use `SubAgentRunConfig.Harnesses`
or `SubAgentRunDefaults.Harnesses`.

Gotchas:
- `.Configure(...)` on a harness whose constructor has no `IConfig<T>` fails at build
  ("constructor does not consume the supplied configuration").
- A constructor parameter whose type name ends in `Config` but is not `IConfig<T>` is
  `HPDHIN011` (even an unrelated service type like `GitConfig`).
- Capture `config.For(context)` once before starting background work; don't re-read later.
- Per-run config changes settings for one execution; it never rebuilds the harness,
  its dependencies or resources.

### 9.2 Services: constructor parameters

Generated activation per parameter:
- `IConfig<T>` → the bound settings handle;
- required reference type → **must** resolve, else an error when the agent is built
  ("requires dependency ... Register it in DI or use UseDependency");
- optional reference type (`IFoo? foo = null`) → resolved or the default;
- value types must be optional with a compile-time default (used literally);
- `ref`/`out`/pointer/inaccessible types → `HPDHIN011`.

Resolution order (`ToolHarnessConstructionContext.GetOptionalService`):
```text
.UseDependency<T>(instance)        registration-local override
→ ISecretResolver                  always the runtime's secrets
→ application DI                   WithServiceProvider(...)
→ [ToolHarnessDependency(typeof(IFoo), typeof(Foo))]   library default, created by HPD
→ error
```

Library default (`[ToolHarnessDependency]` on the harness): the implementation follows
the one-public-constructor rule and is built through the same context (it can take
`ISecretResolver` or other services). Cycles and duplicate defaults are errors (`HPDHIN012`, `HPDHIN013`).

An unused `.UseDependency<T>()` (no constructor parameter of that type) fails at build.

**Ownership** (who disposes):
| Object | Owner |
|---|---|
| The harness instance (generated) | the built agent: disposed with it if `IDisposable`/`IAsyncDisposable` |
| `[ToolHarnessDependency]` default | the built agent |
| `.UseDependency(...)` instance | caller |
| DI-created service | DI container |
| Explicit `WithToolHarness(instance)` | caller |

Rule: the harness lives as long as the agent, across many runs and concurrent calls.
Do not capture per-run or scoped services in the constructor; never keep per-call
state in fields without synchronization.

### 9.3 Secrets
Take `ISecretResolver` as a constructor parameter (always available) and resolve the
key **when the tool runs**, by a configurable secret name (a setting), not a value.
Pattern from WebSearch: default name `Tavily:ApiKey`, override with `WithApiKeySecret(...)`;
a missing key fails the call with a clear message. Sources: appsettings, user secrets,
env vars, `AgentRuntimeBuilder.AddSecretResolver(...)`.

### 9.4 Agent-owned resources: `[ToolHarnessAgentResource]`
For expensive shared state that must outlive one run: registries, dispatchers,
connection pools, language-server/debugger session managers.

```csharp
[ToolHarnessAgentResource(typeof(SessionRegistry))]
public sealed class MyHarness { ... }

internal sealed class SessionRegistry : IAsyncDisposable { public SessionRegistry() { } ... }

// in a tool:
var registry = context.GetAgentResource<SessionRegistry>();   // never dispose it yourself
```

- One instance per built agent that selects the harness; created by generated code.
- The implementation needs an accessible **parameterless** constructor, so it cannot
  receive DI services or config. Build internal services lazily inside it
  (Coding's `CodingDebugResource` builds its own `ServiceCollection` in a `Lazy<>`).
- Disposed with the agent, **after** the harness objects.
- Declare it on the harness class (Coding pattern: `CodingToolHarness`, `LanguageServerWorkspaceRegistry`)
  or on an interface a harness middleware takes in its constructor (docs pattern).
- Must be thread-safe: concurrent runs share it.

### 9.5 Per-input scoped services
`context.Services` in a tool body is an `IServiceProvider` for the current accepted input
(a DI scope created per input, layered over the runtime's own services). Resolve scoped
services there, not in the constructor.

---

## 10. Collapsing (harness level and function level)

Sources: `guides/tools/collapsing-and-containers.md`, `Tools/Attributes/CollapseAttribute.cs`,
`CollapseFunctionAttribute.cs`, `Middleware/Scoping/ContainerMiddleware.cs`,
`Tools/ToolVisibilityManager.cs`, `CollapsingConfig` in `Agent/AgentConfig.cs`,
tests `test/HPD-Agent.ToolHarness.Runtime.Tests/FunctionCollapseIntegrationTests.cs`.
**Function-level collapse is not in the docs.**

### Why
Every visible tool's name, description and JSON schema is sent on every model call.
Collapsing shows the model a one-line **container tool** instead; the real tools appear
only after the model calls the container. Fewer tokens, a cleaner choice for the model,
and instructions that arrive only when relevant.

### Harness level: `[Collapse]` on the class

```csharp
[Collapse(
    "Billing: invoices, refunds and payment status.",            // container description (when to open it)
    FunctionResult = "Billing tools are now available.",           // returned once as the container call result
    SystemPrompt = "Never issue a refund above $500 without approval.",  // injected while expanded
    Middlewares = [typeof(BillingAuditMiddleware)])]               // harness middleware activated on expansion
public sealed class BillingHarness { /* [AIFunction]s */ }
```

- Container tool name = the harness class name (`BillingHarness`).
- Before expansion the model sees the container plus every non-collapsed tool;
  member functions (and skills/subagents of the harness) are hidden.
- After the model calls it: the container disappears, members appear on the
  **next** model iteration, `FunctionResult` is the call's result, `SystemPrompt` is added.
- Without `[Collapse]` all functions are visible.

### Function level: `[CollapseFunction]` on one method

```csharp
[AIFunction]
[CollapseFunction(
    "Debugger session, execution-control and inspection operations.",   // activation description
    FunctionResult = "The debug function is now available. Call debug with one DebugOperation action.")]
[RequiresPermission]
public Task<string> Debug(DebugOperation request, FunctionExecutionContext context, CancellationToken ct) { ... }
```

- Hides **one** function behind a **zero-argument activation tool**.
- Activation name: the function's own name by default (`Debug` stub, then the real `Debug`
  replaces it), or an explicit one: `[CollapseFunction("CollapsedDataTools", "description")]`.
- Same `FunctionResult` / `SystemPrompt` options as `[Collapse]`.
- Best use: a single heavy tool, typically a big action union (Coding `debug`, about 40 actions),
  whose schema is large but which is rarely needed.

### Nesting (both levels)
In a collapsed harness, a collapsed function needs **two** expansions:
```text
start:              BillingHarness                          (container)
call BillingHarness: Visible, CollapsedDataTools, ...        (members; heavy one still an activation stub)
call CollapsedDataTools: CollapsedData                       (real function with full schema)
```
Coding harness uses exactly this: collapsed `CodingToolHarness`, with `Debug` also collapsed inside.

### Lifetime: open for one message turn, collapsed again by the next input (by design)
- Within one message turn (one user input and all the model iterations/tool calls it
  causes), an expanded container stays open across iterations.
- When the message turn ends, `ContainerMiddleware` collapses everything again and drops
  the injected `SystemPrompt`s. The next user input starts fully collapsed; the model
  re-opens what it needs, and the instructions are injected fresh.
- Why: the prompt stays small and instructions never go stale across turns.
- Consequence for harness authors: never assume a harness is open because it was used
  last turn; the description must make it easy to re-open, and `SystemPrompt` must stand alone.
- Side notes: `PersistSystemPromptInjections` is currently not honored (always cleared),
  and a code comment saying expansions persist across turns is out of date.

### Recovery (on by default: `EnableErrorRecovery`)
If the model calls a hidden function directly (`CollapsedData`), a qualified name
(`CollapsedDataTools.CollapsedData`), or passes arguments to an activation, HPD
expands the right container(s) and recovers. A safety net, not a design target:
descriptions should still make the path obvious.
`RecoveryHistoryMode` (Rewrite/Preserve) and `HideToolHarnessInteractionsWithinTurn`
control whether activation calls stay in history (Preserve + false = append-only
history, better prompt-cache reuse).

### Configuration (agent: `AgentConfig.Collapsing`; run: `AgentRunConfig.Collapsing`)
| Setting | Default | Meaning |
|---|---|---|
| `Enabled` | true | Off: containers and activations removed, all members visible (`WithoutHarnessCollapsing()`) |
| `NeverCollapse` | empty | Harness names always shown expanded |
| `NeverCollapseFunctions` | empty | Function selectors (`BillingHarness.Refund` or owner-identity-qualified) shown directly once their parent is visible; unknown selector → `function_collapse_selector_invalid` |
| `EnableErrorRecovery` | true | Hidden-call recovery |
| `RecoveryHistoryMode` | Rewrite | Rewrite or preserve recovered calls in history |
| `HideToolHarnessInteractionsWithinTurn` | true | Hide activation calls from later iterations |
| `CollapseClientTools`, `ClientToolsInstructions`, `McpServerInstructions`, `MaxFunctionNamesInDescription` | | Client tools and MCP containers |

Per run (`CollapsingRunPolicy`): `EnableErrorRecovery`, `RecoveryHistoryMode`,
`HideToolHarnessInteractionsWithinTurn`, `NeverCollapseFunctions` (replaces agent set).
Concurrent runs keep their policies isolated.
(The docs say `AgentRunConfig` does not configure collapsing; that is out of date.)

### Collapse and middleware
- `[Collapse(Middlewares = [...])]`: **expansion-gated** harness middleware, created
  when the container expands (per accepted input).
- `[ToolHarnessMiddleware(typeof(X))]`: **eager** harness middleware, active from input
  admission even while collapsed (e.g. authorization).
- Both wrap only the harness's own functions, closest to them; global middleware still runs.

### Rules for a production harness
1. Collapse any harness with more than a handful of tools, or with instructions only relevant when used.
2. Write the container description as **when to open it** ("Billing: invoices, refunds,
   payment status"), not a list of every tool.
3. Put usage rules in `SystemPrompt` (re-injected each expansion), short acknowledgements in `FunctionResult`.
4. Function-collapse big or rarely used tools (action unions) even inside a collapsed harness.
5. Keep 1–3 everyday tools always visible via `NeverCollapseFunctions` if the model needs them every turn.
6. Design for the model re-opening containers on every new input.
7. Put authorization middleware as eager (`[ToolHarnessMiddleware]`), not expansion-gated.

---

## 11. Middleware: normal vs harness, eager vs expansion-gated

Sources: `concepts/middleware-lifecycle.md`, `guides/middleware/overview.md`,
`custom-middleware.md`, `tool-harness-middleware.md`, Coding harness
`EnvironmentContextMiddleware`, `CodingLanguageServerMiddleware`.

### Middleware vs tool code
Tool code does the domain work and reports domain progress. Middleware is
cross-cutting behavior **around** the loop: policy, auth, audit, retry, timeout,
rate limit, context injection, result formatting, state updates. Rule of thumb:
if it applies to more than one function, or must happen before/after/around the
call rather than inside it, it is middleware.

### Normal middleware (`IAgentMiddleware`)
Hooks (override only what you need):
runtime `BeforeStart/AfterStarted/BeforeStop/AfterStopped`;
input `BeforeInput/AfterInput`; message turn `BeforeMessageTurn/AfterMessageTurn`;
iteration `BeforeIteration/AfterIteration`; `WrapModelTurnStreamingAsync`;
tools `BeforeToolExecution`, `BeforeParallelBatch`; function `BeforeFunction`
(`BlockExecution`, `OverrideResult`), `WrapFunctionCallAsync`, `AfterFunction`;
`BeforeThreadForkCommit`; `OnErrorAsync`.
Order: `Before*` in registration order, `After*`/errors reversed, wrappers first-registered-outermost.

Where it attaches:
| Scope | How |
|---|---|
| Every agent of the runtime (shared instance) | `AgentRuntimeBuilder.WithMiddleware(...)` (+ Replace/InsertBefore/MoveToStart/Remove) |
| One agent (stored with definition) | `AgentConfig.Middlewares` / `AgentConfig.WithMiddleware<T>(config)`; required for `IConfig<T>` middleware |
| One `RunAsync` call | `AgentRunConfig.RuntimeMiddleware` |
| Narrow function hooks only | `.ForToolHarness("Name")`, `.ForFunction("Name")`, `.ForSkill(...)`, `.AsGlobal()` (filters only Before/Wrap/AfterFunction) |

### Harness middleware (`IToolHarnessMiddleware : IAgentMiddleware`)
Declared **on the harness**, ships with it; nobody has to register it separately.
- Gets all normal hooks. Turn and iteration hooks run while the harness pipeline is
  active; **function hooks run only for that harness's own functions**.
- Its own pipeline sits closest to the harness's functions; global middleware still wraps it.
- **New instance per accepted input** (execution-local), disposed at the end of it.
- Extra hooks: `OnHarnessActivatedAsync` (pipeline built; failure blocks it),
  `OnHarnessExpandedAsync` (after expansion commits; reason `ContainerCall`,
  `HiddenFunctionRecovery`, `QualifiedFunctionRecovery`, `RestoredExpansion`;
  cannot veto), `OnHarnessDeactivatingAsync` (reason completed/failed/cancelled/shutdown; reverse order).

### Eager vs expansion-gated
| | Eager `[ToolHarnessMiddleware(typeof(X))]` | Expansion-gated `[Collapse(..., Middlewares = [typeof(X)])]` |
|---|---|---|
| Activates | At every accepted input, even while collapsed | Only when the container expands |
| Without collapsing | Runs | Never runs (no expansion happens) |
| Activation failure | Pipeline doesn't publish | Expansion doesn't commit |
| Use for | authorization, audit, policy, context setup, telemetry, resources needed before tools show | per-use support: transactions, language server sync, context only relevant once tools are used |
| Order in pipeline | First | Appended after eager; torn down first |

- Both may be on one harness with **different** types; same type in both → `HPDAG0214`.
- Base-class middleware precedes derived; array order preserved; wrappers nest in declaration order.
- Coding harness: `[Collapse(Middlewares = [EnvironmentContextMiddleware, CodingLanguageServerMiddleware])]`
  (inject environment info each iteration; keep the language server in sync around file edits).

### Constructing harness middleware (generated)
Allowed constructor shapes:
- parameterless;
- `IConfig<TConfig>` (with `[Middleware("identity")]`; config lives inside the harness's
  config under `middlewares[]` and can be overridden per run:
  `runConfig.Harnesses.For<H>().Middleware<M>().Override(...)`);
- agent-owned resource contract (+ config);
- scoped services: mark `[ToolHarnessMiddlewareLifetime(ToolHarnessMiddlewareOwnership.Services)]`,
  resolved from the per-input DI scope.
Replace a declared one at registration: `options.OverrideMiddleware<M>(ctx => ToolHarnessMiddlewareActivation.ExecutionOwned(new M(...)))`
(cannot add undeclared ones). Requires source generation; reflection registration is rejected.

### Choosing
| Want | Use |
|---|---|
| Behavior that is part of the harness's contract (must always come with it) | Harness middleware |
| Must happen before the model can even see/open the harness | Eager |
| Only needed once tools are actually in use | Expansion-gated |
| App-wide policy unrelated to one harness | Normal runtime middleware |
| App-specific behavior around someone else's harness | Normal middleware `.ForToolHarness("Name")` |
| Per-run extra (debug telemetry) | `AgentRunConfig.RuntimeMiddleware` |

### Rules for a production harness
1. Middleware is per input: keep cross-input state in middleware state
   (`[MiddlewareState]`) or an agent-owned resource, not fields.
2. Authorization/policy → eager. Never expansion-gated (it would not run while collapsed
   and not at all when collapsing is disabled).
3. Give configurable middleware a stable `[Middleware("harness.name")]` identity.
4. Use `OnHarnessDeactivatingAsync`/disposal to release per-input work.
5. Keep middleware side-effect free before returning a stream in `WrapModelTurnStreamingAsync`.

---

## 12. Permissions

Sources: `guides/middleware/permissions.md`, `Permissions/PermissionContracts.cs`,
`Agent/FunctionExecutionCore.cs` (`VerifyPreparedAuthority`), generator
`ValidatePermissionAttribute`, Coding `ExecuteCommandPermissionPolicy`.

### Division of labor
- **The runtime owns the gate.** One shared `PermissionMiddleware`, added with
  `AgentRuntimeBuilder.WithPermissions()`. It is runtime middleware, always active
  (eager by nature), never harness middleware. A harness never writes permission middleware.
- **The harness only declares.** `[RequiresPermission]` on a function, or
  `Permission/PermissionAuthority/PermissionPolicy` on an `[AIFunctionAction]`,
  plus an optional custom policy class.
- **Apps tweak** without touching the harness: overrides on the definition,
  per-run overrides, approval mode.

It answers one question: *may this exact function/action call run?*
It is not a sandbox, path check, tenant check or network rule.

### Harness declaration
```csharp
[AIFunction(Name = "delete_invoice")]
[RequiresPermission(PermissionAuthority = "billing/invoice/delete")]   // default policy
public Task<string> DeleteInvoice(string invoiceId) { ... }

[AIFunction(Name = "refund")]
[RequiresPermission(
    PermissionAuthority = "billing/refund",
    PermissionPolicy = typeof(RefundPolicy))]                             // custom policy
public Task<string> Refund(string invoiceId, decimal amount) { ... }
```
Action-level (per action of one tool):
```csharp
[AIFunctionAction("getStatus", Permission = PermissionRequirement.NotRequired)]
[AIFunctionAction("cancel", Permission = PermissionRequirement.Required,
    PermissionAuthority = "billing/subscription/cancel", PermissionPolicy = typeof(CancelPolicy))]
```
- `PermissionAuthority`: stable, app-meaningful id; what approvals are keyed on.
  Canonical, no control chars, ≤ 512 bytes (`HPD071`).
- `PermissionPolicy`: must implement `IPermissionPolicy` and carry
  `[PermissionPolicyDefinition("id", SemanticVersion = "1")]` (`HPD071`).
- `NotRequired` can't be combined with authority/policy (`HPD070`).
- Subagents require permission by default; functions and skills opt in.

### Default policy (`hpd.permission.default.v1`)
Ask with choices `allow_once`, `allow_session`, `deny_once`, `feedback`.
`allow_session` is dropped without a stable agent id or a writable session store.

### Custom policy
```csharp
[PermissionPolicyDefinition("acme.billing.refund.v1", SemanticVersion = "1")]
public sealed class RefundPolicy : IPermissionPolicy
{
    public ValueTask<PermissionPolicyResult> EvaluateAsync(
        PreparedPermissionInput input, PermissionEvaluationContext context, CancellationToken ct)
    {
        var amount = input.GetRequiredValue("amount").GetDecimal();   // JsonElement; GetRequiredString only for strings
        var limit = context.GetHarnessConfig<BillingConfig>()?.AutoRefundLimit ?? 0m;
        if (amount <= limit)
            return ValueTask.FromResult(new PermissionPolicyResult { Outcome = new PermissionAllow() });
        return ValueTask.FromResult(new PermissionPolicyResult
        {
            Outcome = new PermissionAsk($"Refund {amount:C}?", PermissionRisk.High,
                new PermissionResource(input.GetRequiredString("invoiceId"), "Invoice"),
                [ new("allow_once", "Allow this refund", PermissionDecisionKind.Allow),
                  new("deny_once",  "Deny",              PermissionDecisionKind.Deny) ])
        });
    }
}
```
- Outcomes: `PermissionAllow`, `PermissionDeny(reason, InterruptTurn | ReturnToModel)`,
  `PermissionAsk(reason, risk Low..Critical, resource, 2–16 choices with ≥1 Allow and ≥1 Deny)`.
- Optional `Evidence` (bounded JSON for the UI) and `PersistenceByChoice`:
  `Session` (reuse for agent+authority+action in this session) or `ValidatedRule`
  (store a canonical rule; implement `IValidatedPermissionRulePolicy.MatchesStoredDecision`
  to re-check it on each call). Coding `execute_command` uses validated rules
  ("always allow `npm test` in this workspace").
- Input readers: `GetRequiredString`, `GetBoolean`, `GetRequiredValue` (JsonElement), `EffectiveArguments`, `Action`/`RequireAction()`.
- The policy context can read harness config (`GetHarnessConfig<T>()`), middleware
  config and runtime capabilities.
- Change `SemanticVersion` when the policy's meaning changes (invalidates reuse);
  without a version, reusable choices are removed.
- Policies are created by generated, AOT-safe descriptors resolved by stable id.

### Flow (per call)
resolve binding (function + action) → validate canonical args and freeze authority →
evaluate policy → Allow: invocation-bound grant / Deny: interrupt or tell model /
Ask: reuse stored approval or publish durable `PermissionRequestEvent` → host answers
with `PermissionResponseEvent` (exact id, source, declared choice) →
`PermissionResolvedEvent` → body runs only on Allow.

Safety properties:
- The function core refuses a governed call with no grant ("Permission grant is missing
  for a governed invocation"), so a missing gate fails closed instead of running unguarded.
- Middleware that wraps the call cannot change the granted arguments or function
  (`permission_authority_drift`).
- Inside the tool: `context.Permission.DemandAuthority("billing/refund")` as defense in depth.

### App-side knobs (no harness changes)
| Knob | Where |
|---|---|
| Turn the gate on, `Enforce` (default) or `Bypass` (trusted hosts only) | `WithPermissions(AuthorizationMode)` |
| Require/disable for one function | `AgentConfig.RequirePermissionFor("fn")` / `DisablePermissionFor` / `ClearPermissionOverride` (stored with definition) |
| Per run, by function, action or authority | `AgentRunConfig.Security.PermissionOverrides` |
| Auto-approve Asks for a run | `AgentRunConfig.Security.Approval = AgentApprovalPolicy.AutoApprove` (still journaled) |
| Answer prompts | subscribe to `PermissionRequestEvent` + `RespondInputEvent`; hosted: `POST .../responses`; TUI/bots built in |

### Rules for a production harness
1. Mark every side-effecting function or action; leave pure reads `NotRequired`.
2. Use one authority per **kind of risk** (`billing/refund`, `billing/invoice/delete`),
   stable across versions; document them for app owners.
3. Use actions to give different risks different authorities inside one tool.
4. Write a custom policy only when the decision depends on arguments
   (amounts, paths, commands); return `Allow` for clearly safe inputs to avoid prompt fatigue.
5. Put useful `Reason`, `Risk`, `Resource` (and evidence) on Ask so the UI can show it.
6. Version policies with `SemanticVersion`; bump on semantic change.
7. Re-check with `context.Permission.DemandAuthority(...)` in high-risk bodies.
8. Document that the app must call `WithPermissions()`; governed calls fail without it.

---

## 13. Sandboxing

Sources: `guides/sandboxing/*.md`, `Sandbox/WorkspaceAccess/RuntimeWorkspaceBinding.cs`,
`Middleware/RuntimeProcessExecutionBinding.cs`, `Security/SandboxCapabilityPermission.cs`,
HPD-Environment `WorkspaceAccessContracts.cs` / `IProcessProvider`, Coding `ExecuteCommand`.

### Two separate questions
| | Function permission (§12) | Sandbox capability |
|---|---|---|
| Asks | May this call run? | Given it runs, may it cross this path / network / port / terminal / unsandboxed boundary? |
| Authority | yours (`billing/refund`) | fixed: `sandbox/filesystem-read`, `-write`, `network-egress`, `local-binding`, `interactive-terminal`, `unsandboxed-execution` |
| Choices | policy-defined | `allow_once`, `allow_for_turn`, `deny_once` |
Same `PermissionRequest/Response/ResolvedEvent` contract, but separate grants:
auto-approving functions never approves a sandbox escape, and vice versa.

### Who owns what
- **App/runtime** chooses the boundary: `AgentRuntimeBuilder.WithSandbox(providerModule, request)`
  - Host Process (`HostProcessSandbox.ForDirectory(path, readOnly)`): macOS Seatbelt,
    Linux bubblewrap/namespaces/seccomp, Windows AppContainer (no network);
  - Host Containers (one retained container per session, pinned image);
  - Apple Virtualization (guest VM).
  Shared by all agents; created lazily on the first message turn (a broken sandbox fails
  there, not in `BuildAsync`); reused per workspace; released with the runtime.
- **The Environment backend** places processes, projects the workspace, enforces isolation,
  cleans up, and publishes two bindings into `context.RuntimeCapabilities`.
- **The harness** consumes those bindings. It never picks a container, VM, host path or
  process API itself.

### The two bindings a harness uses
```csharp
if (!context.RuntimeCapabilities.TryGet<RuntimeWorkspaceBinding>(out var workspace))
    return "No workspace is configured for this agent.";   // fail clearly, don't fall back to the host
```
- `RuntimeWorkspaceBinding`: `Files` (`IWorkspaceFileStore`: `GetInfoAsync`, `ReadTextAsync`,
  `ReadBytesAsync`, `WriteTextAsync`, `WriteBytesAsync`, `DeleteAsync`, `CreateDirectoryAsync`),
  `Paths` (`IWorkspacePathMapper`: logical `WorkspacePath` <-> execution path/URI),
  `WorkingDirectory`, `Roots` (multi-root, read-only roots refuse writes), `Content`.
- `RuntimeProcessExecutionBinding`: `ProcessProvider` (`IProcessProvider`: `StartAsync`, `RunAsync`,
  `WaitAsync`, `ReadOutputAsync`, `SignalAsync`, `StopAsync`, ...), `ExecutionTarget`,
  `Isolation` (`ProcessIsolationPolicy`), `Platform`, `EnforcementLocation`.

Rules: all file access through `workspace.Files` with `WorkspacePath`s (no `System.IO.File`
on host paths); all processes through `ProcessProvider` with the binding's target and
isolation (no `Process.Start`). Then the same harness works on host, container or VM,
and the app's sandbox actually applies.

### Escalation (crossing the boundary)
Coding `execute_command` pattern: run under the isolation policy → on a recognizable
violation, classify the capability → ask (`PermissionDomains.SandboxCapability`) →
on allow, retry **once** with a narrow exception (one path rule, local binding, or network
mode) → on deny, return the original sandboxed failure. File tools never escalate;
writes to a read-only root are refused.

**Gap:** the helper that builds these requests (`SandboxCapabilityPermission`) is
`internal`. A custom harness must build the `PermissionRequestEvent` itself with
`context.RequestAsync(...)` (domain `SandboxCapability`, `sandbox/...` authority, the
three standard choices) and publish `PermissionResolvedEvent`. Docs also say a core
`SandboxCapabilityGate` and post-approval revalidation are future work; today enforcement
is the provider plus the harness.

### App-side posture
Per run: `Security.Approval` (review / auto-approve functions), `Security.Sandbox.Escape`
(`AgentSandboxEscapePolicy`: `Ask` (default) or `Deny`; a harness must honor `Deny` by not asking) and `Workspace`. Typical profiles:
approval required (review + enforced + ask), sandboxed autonomy (auto-approve + enforced + ask),
full access (auto-approve + no sandbox).

### Rules for a production harness
1. Any file, process or network work goes through the runtime bindings, never host APIs.
2. Handle "no sandbox configured" explicitly with a clear tool error.
3. Work in `WorkspacePath`s; map to execution paths only for process arguments.
4. Respect read-only roots; never escalate silently.
5. Escalate narrowly (one resource, one retry, no recursion) and keep the original failure on deny.
6. Still mark the function `[RequiresPermission]`: the sandbox limits what a call can do,
   permission decides whether it runs.
7. Document for app owners which backend features the harness needs (network, ports, terminal).

---

## Open questions

- **Docs drift:** `concepts/tools-functions-and-harnesses.md` and `getting-started/tool-harness.md`
  still say `IHarnessConfig<T>`; the type is now `IConfig<T>` (see `changelog/component-configuration.md`).
- **Docs drift (collapse):** `collapsing-and-containers.md` says `AgentRunConfig` does not configure
  collapsing, but `AgentRunConfig.Collapsing` (`CollapsingRunPolicy`) exists. `[CollapseFunction]` is undocumented.
- **Sandbox escalation API is internal:** `SandboxCapabilityPermission` is `internal`; custom harnesses
  have no public helper to raise sandbox capability requests.
- **Description sources (resolved):** functions and top-level parameters:
  `[AIDescription]` > `System.ComponentModel.[Description]` > `[AIFunction(Description=)]` >
  fallback `"Function: Name"`. Properties of complex argument types (records, action-union
  cases) read **only** `System.ComponentModel.[Description]` (use `[property: Description("...")]`
  on positional records). XML `<summary>`/`<param>` docs are **not** read into schemas.
  Sources: `CapabilityAnalyzer.cs:1065`, `ParameterAnalyzer.cs:97`, `AIContractAnalyzer.cs:485`.
- **Testing infrastructure:** the scripted `FakeChatClient` (`EnqueueToolCall`) used by the
  framework's own tests lives in `test/HPD-Agent.Tests/Infrastructure` and is not a shipped
  package; harness authors need their own scripted `IChatClient`. Model evals: `HPD-Agent.Evaluations`.
- Client tools.
- AOT and the full diagnostics list.
- Testing a harness.
