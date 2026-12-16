# Configure A Harness Per Run

`AgentRunConfig.Harnesses` changes only declared execution settings for one run. The partial override is captured before asynchronous execution and cannot change the agent's definition.

## JSON Or YAML

```yaml
harnesses:
  - name: SearchHarness
    config:
      maxResults: 5
```

```json
{
  "harnesses": [
    {
      "name": "SearchHarness",
      "config": {
        "maxResults": 5
      }
    }
  ]
}
```

A run override names the harness by its exact activation identity or by its class name when that name is unique among the agent's selected harnesses.

Supplying `maxResults` preserves every other agent setting:

```text
Agent endpoint       = https://search.internal
Agent maxResults     = 20
Run maxResults       = 5
Effective endpoint   = https://search.internal
Effective maxResults = 5
```

Only properties marked `[RunOverridable]` can be supplied. Construction-only properties fail before execution:

```text
HarnessRunOverrideNotSupported
harnesses[0].config.endpoint
This setting is construction-only.
```

## Typed C#

The generator emits a presence-aware override type from the settings contract:

```csharp
var runConfig = new AgentRunConfig();

runConfig.Harnesses
    .For<SearchHarness>()
    .Override(new SearchConfigOverrides
    {
        MaxResults = 5
    });

await runtime.RunAsync(
    "Find the API documentation",
    runConfig: runConfig);
```

Omitted wrapper properties mean “preserve the agent value.” They do not overwrite the setting with the property type’s default.

## Patch Rules

| Input | Result |
| --- | --- |
| Property omitted | Preserve the resolved value |
| Explicit value | Replace that property |
| Explicit null | Assign null only when the setting permits it |
| Nested object | Patch supplied child properties |
| List | Follows the member’s `Combine` rule: `Replace` (the default), `Append` (the run’s items follow), `Narrow` (the run must keep every lower item) or `Subset` (every item must be in the lower layer). A violation names the item and the layer |
| Dictionary | Replace the complete value |
| Reset | Restore the definition's value |

Unknown fields, duplicate fields, and incorrect case fail with the configuration path.

Several layers for one harness (inherited layers, then the run) combine by the same rules. A `Narrow` or `Subset` member cannot be reset to a looser value than a lower layer gave.

## Reset To The Definition's Value

```yaml
harnesses:
  - name: SearchHarness
    resets:
      - /maxResults
```

Typed equivalent:

```csharp
runConfig.Harnesses
    .For<SearchHarness>()
    .Override(
        new SearchConfigOverrides(),
        "/maxResults");
```

A reset restores the value the agent's definition gives, and undoes every run layer beneath it. The library default applies only where the definition gives none:

```text
Library default = 10
Agent setting   = 20
Lower run layer = maxResults 30
Run reset       = /maxResults
Effective run   = 20
```

The same holds for harness middleware and global middleware: a reset returns the setting to what the agent config, the harness declaration or the middleware registration gives.

Reset pointers use RFC 6901 syntax. A reset cannot overlap a supplied value or another reset on the same path or an ancestor/descendant path.

## Middleware

Middleware a harness declares is patched inside that harness entry, by identity:

```yaml
harnesses:
  - name: DatabaseHarness
    config:
      middlewares:
        - name: rateLimit
          config:
            requestsPerMinute: 5
```

```csharp
runConfig.Harnesses.For<DatabaseHarness>().Middleware<RateLimitMiddleware>()
    .Override(new RateLimitConfigOverrides { RequestsPerMinute = 5 });
```

Global middleware uses a top-level `middlewares` list with the same entry shape and rules:

```csharp
runConfig.Middlewares.For<RateLimitMiddleware>()
    .Override(new RateLimitConfigOverrides { RequestsPerMinute = 20 });
```

The middleware instance is not rebuilt; it reads the run's value with `config.For(context)`.

## Configure Child Harnesses

`SubAgentRunConfig.Harnesses` applies to direct child agents. It uses the same generated override types and patch rules as `AgentRunConfig.Harnesses`, but each named harness is resolved in the invoked child agent's registry:

```csharp
var childRun = new SubAgentRunConfig
{
    Target = SubAgentTarget.All
};

childRun.Harnesses
    .For<SearchHarness>()
    .Override(new SearchConfigOverrides
    {
        MaxResults = 5
    });

await parentAgent.RunAsync(
    "Research the request",
    subAgentRunConfigs: [childRun]);
```

To give descendants of that child an explicit default, use `SubAgentRunDefaults.Harnesses`:

```csharp
var descendantDefaults = new SubAgentRunDefaults();

descendantDefaults.Harnesses
    .For<SearchHarness>()
    .Override(new SearchConfigOverrides
    {
        MaxResults = 3
    });

var childRun = new SubAgentRunConfig
{
    DescendantDefaults = descendantDefaults
};
```

The same portable shape is available in serialized run configuration:

```yaml
subAgentRunConfigs:
  - target:
      kind: all
    harnesses:
      - name: SearchHarness
        config:
          maxResults: 5
```

Parent `AgentRunConfig.Harnesses` is never forwarded automatically. The child must register the named owner and has its own construction settings, dependencies, middleware, and runtime configuration binding.

## Isolation And Ownership

- Each accepted input captures its own immutable effective snapshot.
- Concurrent runs cannot mutate one another’s harness settings.
- A handle from a different agent or harness owner is rejected.
- Run overrides do not replace constructor dependencies.
- Run overrides do not recreate shared middleware resources.
- Parent harness overrides do not propagate implicitly to a child; use `subAgentRunConfigs` for an explicit targeted child setting.
- `SubAgentRunDefaults.Harnesses` provides explicit defaults for further descendants.
- The internal agent and harness binding is runtime-only and is not serialized.

This API changes harness settings for an execution. It is not a live configuration update for an agent the runtime already built. To change a stored agent's settings, update its definition with `runtime.Agents.UpdateAsync(...)`; the next run builds the new definition.

## Related

- [Configure A Tool Harness](configure-a-tool-harness.md)
- [Tool Harness Configuration Reference](../../reference/harness-configuration.md)
