# Component Configuration Reference

Tool harnesses and middleware are components. A component may declare one config record. A record with run-changeable members is received through an `IConfig<T>` handle in the constructor; one with none is received directly. This reference covers that contract, the configuration shapes, per-run entries, and diagnostics.

## Public Authoring Types

| Type | Purpose |
| --- | --- |
| `IConfig<T>` | A component's configuration handle: `AgentDefaults` and `For(context)` |
| `IConfigContext` | A context that carries the configuration captured for its run |
| `IConfigValidator` | Optional semantic and cross-field validation |
| `AgentConfigAttribute` | Marks a config record (`sealed partial record`) |
| `RunConfigAttribute` | Marks a member a run may change, with its `Combine` rule |
| `ProcessLocalAttribute`, `SettingsValueAttribute`, `SettingsJsonAttribute` | Code-only members and whole-value members (see [Add A Setting](../guides/agents/add-a-setting.md)) |
| `MiddlewareAttribute` | Declares a middleware's stable configuration identity |
| `ToolHarnessDependencyAttribute` | Declares an agent-owned default dependency |
| `ToolHarnessAgentResourceAttribute` | Declares an agent-lifetime resource available to harness middleware |
| `HarnessRunOverride`, `MiddlewareRunOverride` | Portable serialized run override entries |
| `SubAgentRunConfigs` | Per-input shared and exact direct-child run overrides |
| `SubAgentRunDefaults` | Explicit portable defaults for further descendants |

## Receiving Configuration

Every component receives configuration the same way, whatever its lifetime:

| Component | Lifetime |
| --- | --- |
| Global middleware | Agent runtime, start to stop |
| Tool harness | Agent |
| Harness middleware | Per execution |

A component's config is one `[AgentConfig]` record, the same type the agent definition and a run use:

```csharp
[AgentConfig]
public sealed partial record RateLimitConfig
{
    [RunConfig(Combine.Replace)] public partial int RequestsPerMinute { get; init; } = 60;
    public partial int BurstLimit { get; init; } = 10;
}

[Middleware("rateLimit")]
public sealed class RateLimitMiddleware(IConfig<RateLimitConfig> config) : IAgentMiddleware
{
    public Task BeforeStartAsync(BeforeStartContext context, CancellationToken cancellationToken)
    {
        var burst = config.AgentDefaults.BurstLimit;      // no run exists yet
        return Task.CompletedTask;
    }

    public Task BeforeFunctionAsync(BeforeFunctionContext context, CancellationToken cancellationToken)
    {
        var current = config.For(context);                // this run's effective configuration
        return Task.CompletedTask;
    }
}
```

- `config.For(context)` works with any run-scoped context: harness functions, harness activation, permission evaluation, and the input, turn, iteration, tool-execution, function, and error hooks.
- `config.AgentDefaults` is the agent-level value. Use it in constructors and in start and stop hooks, whose contexts carry no run.
- `config.Middleware<TConfig>(context, identity)` reads another middleware in the same scope. A harness uses it to read middleware it declares.
- A record with at least one `[RunConfig]` member must be taken as `IConfig<T>`. Taking it plainly in the constructor is the compile error `HPDCFG020`, because the component would read the agent's value and ignore every run.
- A record with no `[RunConfig]` member cannot change per run, so the component takes it plainly (`public sealed class IndexHarness(IndexSettings settings)`), with the same JSON, YAML, schema and validation.
- A component that takes `IConfig<T>` is constructed by the framework, so registering an instance of a configurable middleware fails.
- A middleware class works globally and inside a harness. Declare it on a harness with `[ToolHarnessMiddleware]` or `Collapse.Middlewares`.

## Constructor Contract

A native tool harness has exactly one public constructor. The generator emits a direct activation delegate for the concrete owner.

Constructor parameters may be:

- one `IConfig<T>`;
- service dependencies resolved from the precedence below;
- optional parameters with valid defaults.

Precedence:

```text
registration UseDependency
    → application DI
    → ToolHarnessDependency default
    → missing-dependency error
```

The generic `WithToolHarness<T>()` registration does not impose a `new()` constraint.

## Config Records

A config record is a `sealed partial record` marked `[AgentConfig]`. Its members are `partial` properties with `{ get; init; }`, so the generator can track which a document or a run set. They need no JSON context; the generator emits the member table the reader and schema use.

Supported values:

```text
string
bool
signed and unsigned integers
float, double, decimal
enum (camelCase strings on the wire)
TimeSpan
nullable forms of the above
ImmutableArray<T> of the above
ImmutableDictionary<string, string>? and ImmutableDictionary<string, object>?
nested [AgentConfig] record (a group that layers member by member)
[SettingsValue] record (replaced as one unit)
[SettingsJson] record (read by System.Text.Json, replaced as one unit)
```

A record holds at most 64 members (`HPDCFG014`). An unsupported member type is `HPDCFG015`. A component's config travels as JSON, so a `[ProcessLocal]` member is an error (`HPDCFG001`). Config records are immutable: change one with `with`.

## Construction Wire Shape

```yaml
toolHarnesses:
  - name: MyApp:MyApp.Tools:SearchHarness
    functions:
      - search
    config:
      maxResults: 20
    metadata:
      provider: internal
```

The property names are case-sensitive camelCase. `name` is the harness's exact activation identity
(`Assembly:Namespace:Name`), as `runtime.Composition.ToolHarnesses` lists it; a class name alone is
refused with `agent_harness_unknown`, and the error suggests the identity. Each `functions` entry
must be a function the harness declares (`agent_harness_function_unknown` otherwise). `functions`
and `metadata` are optional.

### Middleware Configuration

Declaring a configurable middleware on a harness adds its configuration to the harness configuration. The harness config record does not repeat it, and a harness without an `IConfig<T>` constructor parameter still accepts it. Harness middleware entries use the same `name` and `config` shape as global entries:

```yaml
toolHarnesses:
  - name: MyApp:MyApp.Data:DatabaseHarness
    config:
      middlewares:
        - name: rateLimit
          config:
            requestsPerMinute: 20
middlewares:
  - name: rateLimit
    config:
      requestsPerMinute: 60
```

`middlewares` is reserved inside a harness `config`. A harness entry configures middleware that the harness already declares; it cannot activate, remove, or reorder middleware. A global entry activates and configures its middleware. Omitted entries and fields keep the generated defaults. Identities are exact and case-sensitive. Unknown, duplicate, or undeclared entries fail.

Each scope owns its own effective configuration, even when the same middleware type is used globally and in several harnesses.

### Code Registration

```csharp
var definition = new AgentConfig()
    .WithToolHarness<DatabaseHarness>(options => options
        .Configure(new DatabaseConfig { MaxRows = 500 })
        .ConfigureMiddleware<RateLimitMiddleware>(new RateLimitConfig { RequestsPerMinute = 20 }))
    .WithMiddleware<RateLimitMiddleware>(new RateLimitConfig { RequestsPerMinute = 60 });
```

These `AgentConfig` methods write the same `toolHarnesses` and `middlewares` entries as the YAML
above. `AgentRuntimeBuilder.WithMiddleware(instance)` registers a shared middleware instance
without configuration for every agent of the runtime; a middleware a definition declares
supersedes the shared instance of the same type for that agent.

## Run Wire Shape

```yaml
harnesses:
  - name: SearchHarness
    config:
      maxResults: 5
    resets:
      - /mode/route
```

Run entries are partial patches over the agent’s effective configuration. `resets` entries use non-root RFC 6901 pointers, relative to the component's `config`.

List members follow the `Combine` rule on their `[RunConfig]` attribute (`Replace`, `Narrow` or `Subset`); dictionaries are replaced whole. A middleware reset is `/middlewares/{id}/{member}`; resetting a whole middleware is refused with `override_reset_invalid`. A reset of a construction-only or unknown member is also refused (`override_reset_invalid`, `override_reset_unknown`), and reset-pointer errors are reported at `{entry}.config.resets`.

Harness middleware entries are patched by identity, not array position:

```yaml
harnesses:
  - name: DatabaseHarness
    config:
      middlewares:
        - name: rateLimit
          config:
            requestsPerMinute: 5
    resets:
      - /middlewares/rateLimit/requestsPerMinute
```

A patch entry merges into the named middleware's effective configuration and leaves other entries in place. In reset pointers, the identity is one segment; escape `~` as `~0` and `/` as `~1`. Only members marked `[RunConfig]` can change per run; a run that sets another is refused with `override_not_overridable` and the member's path.

Global middleware uses a top-level `middlewares` list with the same entry shape:

```yaml
middlewares:
  - name: rateLimit
    config:
      requestsPerMinute: 20
    resets:
      - /burstLimit
```

The instance keeps running across runs; only the value `config.For(context)` returns changes.

The run configuration cannot supply constructor dependencies, executable objects, raw configuration handles, middleware resources, or dependency implementation types.

## Run Entries In Code

A run entry uses the config record itself. The generator tracks which members you set, so `new SearchConfig { MaxResults = 5 }` changes `MaxResults` and leaves every other member as the agent has it. An explicit `null` is a value for a nullable member. Setting a member that is not `[RunConfig]` compiles, and `.Override(...)` refuses it with `override_not_overridable` and the member's path.

```csharp
runConfig.Harnesses
    .For<SearchHarness>()
    .Override(new SearchConfig
    {
        MaxResults = 5
    });
```

Middleware configuration uses the middleware's config record. The identity comes from the generated definition:

```csharp
runConfig.Harnesses
    .For<DatabaseHarness>()
    .Middleware<RateLimitMiddleware>()
    .Override(new RateLimitConfig
    {
        RequestsPerMinute = 5
    }, "/burstLimit");
```

Reset pointers passed to `Middleware<T>().Override(...)` are relative to that middleware's configuration.

Global middleware uses `Middlewares.For<T>()`:

```csharp
runConfig.Middlewares
    .For<RateLimitMiddleware>()
    .Override(new RateLimitConfig { RequestsPerMinute = 20 });
```

## Effective Configuration

```text
library defaults
  → AgentConfig (toolHarnesses[].config and middlewares[].config, written in a file or by
    Configure, ConfigureMiddleware, and WithMiddleware<T>(config))
  → run override
```

Rules:

- `AgentConfig` entries patch library defaults.
- `.Configure(...)` is a complete value for harness-owned fields. Middleware entries from `AgentConfig` are kept.
- Run overrides patch the effective agent configuration.
- Reset restores the definition's value: what the agent config, the harness declaration or the middleware registration gives, and the library default where the definition gives none. It undoes every run layer beneath it.
- A list follows its member's `Combine` rule (`Replace`, `Narrow`, `Subset`); a dictionary is replaced whole.
- Only set members are written to a run entry's JSON. Explicit null is valid only for nullable members.

## Owner Binding

Runtime configuration is bound to:

- one built-agent identity token;
- one exact registered owner: a harness, a middleware in a harness, or a global middleware;
- one accepted execution;
- one immutable effective configuration catalog.

Matching configuration CLR types is insufficient. Wrong-agent and wrong-owner bindings fail with `HarnessConfigurationOwnerMismatch`.

## Diagnostics

| Code | Meaning |
| --- | --- |
| `HarnessNotRegistered` | Run override names no owner in this agent |
| `DuplicateHarness` | Harness or override appears more than once |
| `override_unknown_member` | Unknown or incorrectly cased member |
| `override_duplicate_member` | Duplicate member |
| `override_invalid_type`, `override_invalid_value` | Wrong JSON shape or scalar type, or a value the member refuses |
| `override_null_not_allowed` | `null` for a member that is not nullable |
| `override_not_overridable` | A member not marked `[RunConfig]` supplied for a run |
| `override_narrow_violation`, `override_subset_violation` | A `Narrow` list dropped a lower item, or a `Subset` list added one |
| `override_reset_unknown`, `override_reset_invalid`, `override_reset_conflict` | Reset names no member, is malformed or targets a whole section, or overlaps another target in the same layer |
| `HarnessRunOverrideNotSupported` | A run entry names a caller-supplied harness instance |
| `HarnessConfigurationUnbound` | No captured execution binding exists |
| `HarnessConfigurationOwnerMismatch` | Handle belongs to another agent or owner |
| `MiddlewareNotDeclared` | Harness entry names no configurable middleware in this harness |
| `MiddlewareNotRegistered` | Global run entry names no configurable middleware in this agent |
| `DuplicateMiddleware` | Middleware entry or registration appears more than once |
| `middleware_config_not_supported` | Configuration supplied for middleware that does not take `IConfig<T>` |
| `middleware_config_conflict` | A configurable middleware is also registered in DI |

JSON and YAML configuration errors include line and column information.

## Subagent Overrides

`SubAgentRunConfig` entries use the same portable `harnesses` envelope. Entries
are supplied through `subAgentRunConfigs`; each entry must target the shared
baseline or one exact declaration:

```csharp
var childRun = new SubAgentRunConfig
{
    Target = SubAgentTarget.All
};

childRun.Harnesses
    .For<SearchHarness>()
    .Override(new SearchConfig
    {
        MaxResults = 5
    });
```

The child binds the entry against its own registered owner catalog and creates a new runtime configuration binding. Matching the parent's harness type or display name is insufficient.

An exact target overlays the `SubAgentTarget.All` entry field by field only for
that declaration:

```csharp
var reviewerRun = new SubAgentRunConfig
{
    Target = SubAgentTarget.Declared<SearchToolHarness>(
        nameof(SearchToolHarness.Researcher))
};

reviewerRun.Harnesses
    .For<SearchHarness>()
    .Override(new SearchConfig
    {
        MaxResults = 5
    });
```

Use the `.For<T>()` helper so the harness identity is resolved from the
generated registration rather than handwritten.

`SubAgentRunDefaults` carries explicit defaults to further descendants: harness and middleware entries, every run section except `clients`, and `resets`. Parent `AgentRunConfig.Harnesses` never propagates implicitly. A parent's security does layer beneath a child's, so a child cannot loosen what its parent narrowed. Descendant defaults and a more specific child override are applied in that order using the normal patch and reset rules.

Runtime configuration handles, built-agent tokens, dependency instances, middleware instances, and object graphs are never propagated.

## Ownership

| Object | Owner |
| --- | --- |
| Generated harness | The built agent, disposed with the runtime |
| Dependency created by HPD default | The built agent, disposed with the runtime |
| `UseDependency` instance | Caller |
| DI-created dependency | DI container |
| Explicit harness instance | Caller |

Agent-owned harness objects are released before agent-owned resources.

### Middleware resources

`[ToolHarnessAgentResource(typeof(TImplementation))]` declares a resource
contract for generated harness middleware activation. The generator creates
the implementation with a parameterless constructor. Resources are created
once per built agent that selects the declaring harness, can be requested by
middleware constructors using the declared contract, and are disposed with that
agent after its owned harness objects. This is separate from
`[ToolHarnessDependency]`, which supplies a constructor dependency to the
harness itself through the normal dependency resolver.

## Deferred

The current contract does not provide live mutation of a built agent's configuration (updating a stored definition retires the built agent instead), file watching, resource hot swapping, runtime dependency replacement, capability-graph revision APIs, or implicit subagent harness-override propagation. Explicit subagent overrides are supported.
