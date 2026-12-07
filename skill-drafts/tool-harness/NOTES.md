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

## Open questions

- **Description sources:** the Coding harness uses `System.ComponentModel.[Description]`
  and XML `<param>` docs on records instead of `[AIDescription]`. Confirm which the
  generator accepts and pick one for the skill.
- **`ToolBody` handling:** only documented in enum comments; needs a worked example.

## Still to cover

- Settings: `IConfig<T>`, `IConfigValidator`, `[RunOverridable]`, per-run config.
- Dependencies: DI vs `.UseDependency`, library defaults, disposal ownership.
- Agent-owned resources and harness middleware.
- Events from tools, background work, client tools.
- Permissions and sandboxing in depth.
- Collapse and keeping the tool surface small.
- AOT and the full diagnostics list.
- Testing a harness.
