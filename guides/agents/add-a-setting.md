# Add A Setting

A setting is one record. The same record is the agent's definition, a run's change, and a harness's or middleware's config. This page shows how to declare one, how a run changes it, and how a component receives it.

## Declare The Record

```csharp
using System.Collections.Immutable;
using HPD.Agent;

[AgentConfig(Section = "search")]
public sealed partial record SearchSettings
{
    [RunConfig(Combine.Replace)] public partial int MaxResults { get; init; } = 10;
    [RunConfig(Combine.Narrow)] public partial ImmutableArray<string> DeniedSites { get; init; }
    public partial string Index { get; init; } = "main";
}
```

- The record is `sealed partial` and marked `[AgentConfig]`. `Section` is the wire name used as the root of error paths.
- Members are `partial` properties with `{ get; init; }`. The generator writes their bodies, and records which members were set, so "left out" and "set to the default" are different. The generated bodies use the C# 14 `field` keyword. A record holds at most 64 members.
- A member with `[RunConfig(Combine...)]` may be changed by a run. A member without it is definition-only: a run that sets it is refused with `override_not_overridable` and the member's path.
- Reading a member is plain: `settings.MaxResults` is an `int`, and an unset member reads as its initializer.

The `Combine` rule says how a run's value meets the value beneath it:

| Rule | Valid on | Meaning |
| --- | --- | --- |
| `Replace` | Any member | The later value wins |
| `Narrow` | `ImmutableArray<T>` and non-nullable enums | The later layer keeps every lower item and may only add. Suits deny lists |
| `Subset` | `ImmutableArray<T>` | Every later item must be in the lower layer. Suits allow lists. A list no lower layer set is unrestricted, so the first list that sets it is accepted and bounds the layers above it; a list set empty allows nothing |

A rule on a type it does not suit is a compile error (`HPDCFG012`).

Supported member types: strings, `bool`, numbers, enums, `TimeSpan`, nullable forms of those, `ImmutableArray<T>`, `ImmutableDictionary<string, string>?`, `ImmutableDictionary<string, object>?`, and these record kinds:

| Member holds | Mark the nested record with | Behavior |
| --- | --- | --- |
| A group of settings | `[AgentConfig]` | Layered member by member; a run that sets one leaf keeps the others. Reset pointers may name a leaf or the group |
| A whole value, such as a record of limits | `[SettingsValue]` | A run replaces it as one unit. It may not hold lists |
| A polymorphic or deeply nested record | `[SettingsJson]` | Read and written by System.Text.Json (register it in the JSON context), replaced as one unit |
| A live object or delegate (a client, a callback) | `[ProcessLocal]` on the member | Code only. It is layered by `Replace`, never written to JSON, and a document that names it is refused. Not allowed in a harness's or middleware's settings, which travel as JSON (`HPDCFG001`) |

Enums are camelCase strings in JSON, and numbers are refused. An unsupported member type is `HPDCFG015`.

Add checks that a type cannot express with `IConfigValidator`, throwing `AgentRunConfigurationException` for a stable code and path:

```csharp
public sealed partial record SearchSettings : IConfigValidator
{
    public void Validate()
    {
        if (MaxResults < 1)
            throw new AgentRunConfigurationException(
                "SearchSettingsInvalid", "config.maxResults", "MaxResults must be positive.");
    }
}
```

## Change It For One Run

A run uses the same record and sets only the members it wants to change. For a harness:

```csharp
var runConfig = new AgentRunConfig();

runConfig.Harnesses
    .For<SearchHarness>()
    .Override(new SearchSettings { MaxResults = 5 });

await runtime.RunAsync("Find the API documentation", runConfig: runConfig);
```

`Override` takes reset pointers after the config, relative to it: `.Override(new SearchSettings(), "/maxResults")` returns `MaxResults` to the agent's value. In JSON the same run is:

```json
{
  "harnesses": [
    { "name": "SearchHarness", "config": { "maxResults": 5 } }
  ]
}
```

Only the members you set are written. A member left out inherits, a value sets it, `null` clears a nullable member, and a reset returns a member to the agent's value. Mistakes are refused with `AgentRunConfigurationException`, a code and the full path (`override_unknown_member`, `override_not_overridable`, `override_narrow_violation`, ...). See [Run Settings](configure-by-task.md#run-settings) for the rules and the built-in settings (`AgentRunConfig.ToolOutputs`, `Voice`, `Compaction`, ...), which a run sets the same way.

The agent's own value is set when the component is registered:

```csharp
assistant.WithToolHarness<SearchHarness>(options => options
    .Configure(new SearchSettings { MaxResults = 20, Index = "docs" }));
```

## In A Library Outside Core

A setting does not have to live in `HPD-Agent`. A library that references `HPD-Agent` and the HPD source generator (and nothing else of ours) can give the agent a section of its own, with no change to core and no glue code. Add `AgentSection = true` to the record:

```csharp
using System.Collections.Immutable;
using System.Text.Json.Serialization;
using HPD.Agent;

namespace Acme.Browser;

[AgentConfig(Section = "browser", AgentSection = true)]
[JsonConverter(typeof(SettingsJsonConverter<BrowserSettings>))]
public sealed partial record BrowserSettings
{
    [RunConfig(Combine.Replace)] public partial bool Headless { get; init; }
    [RunConfig(Combine.Replace)] public partial int? PageTimeoutSeconds { get; init; }
    [RunConfig(Combine.Narrow)] public partial ImmutableArray<string> BlockedHosts { get; init; }
    public partial int ViewportWidth { get; init; } = 1280;
    [ProcessLocal] public partial object? DriverFactory { get; init; }
}
```

The library's project references core and the HPD source generator as an analyzer, which is how every library that declares settings does it (shown here as project references; use the package or project reference your build uses):

```xml
<ProjectReference Include="HPD-Agent.csproj" />
<ProjectReference Include="HPD-Agent.SourceGenerator.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
```

The generator cannot add a property to `AgentConfig`, which lives in another assembly, so it writes C# 14 extension members. The library needs `LangVersion` 14 or later, which is the default on .NET 10. A user of the library writes:

```csharp
var config = new AgentConfig { Name = "web" }
    .WithBrowser(b => b with { Headless = true, ViewportWidth = 900 });   // or .WithBrowser(new BrowserSettings { ... })

bool headless = config.Browser.Headless;     // a BrowserSettings; an unset section reads its defaults

var run = new AgentRunConfig()
    .WithBrowser(b => b with { PageTimeoutSeconds = 5 });   // only what the run names
BrowserSettings? whatTheRunSets = run.Browser;              // null when the run does not set the section

BrowserSettings effective = AgentSettingsSections.Resolve<BrowserSettings>(config, run);
```

`run.Browser` and `run.WithBrowser(...)` exist only when the record has a `[RunConfig]` member, as with core sections; a record with none is a definition-only section.

What the section gets, exactly as the core sections do:

- **The wire.** `{ "browser": { "headless": true } }` sits beside `toolOutputs`, `voice` and the rest, in an agent definition, a run, `descendantDefaults` and a workflow run entry. Names are camelCase and case-sensitive, and the strict reader refuses an unknown member, a repeated one, a wrong type, and in a run a definition-only member, each with its path (`browser.viewportWidth`). Only set members are written.
- **Layering and resets.** `Replace`, `Narrow` and `Subset` combine through sub-agent defaults, workflows, nodes and invocations. `"resets": ["/browser/headless"]` returns a member to the agent's value; a run cannot reset away a narrowing a lower layer made.
- **Process-local members.** `config.ToPortable()` and writing the definition to JSON refuse a set `DriverFactory` (`RuntimeOnlyProviderConfiguration`, path `browser.driverFactory`); `Clone()` keeps it by reference.
- **Copies.** `AgentConfig.Clone()`, run snapshots and `AgentRunConfig.Layer` carry the section.

The section is registered when the library loads: the generator writes a `[ModuleInitializer]` that calls `AgentSettingsSections.Register<BrowserSettings>()`. A .NET module initializer runs when the library's code is first used, so a host that reads JSON naming `browser` before it touches the library must reference a type of the library first, or call `AgentSettingsSections.Register<BrowserSettings>()` itself. Until then `browser` is not known, and reading it fails with `unknown section 'browser'`; the section is never silently dropped.

Names must be unique. The generator reports `HPDCFG016` for a section with no name, a name that is not camelCase letters and digits, or a record that cannot be a section, and `HPDCFG017` when the name is a member core already has (`voice`, `resets`, `clients`, ...) or another record of the same project declares it. Two libraries that both declare `browser` fail when the second registers, naming both types. A harness's or middleware's config is an `[AgentConfig]` record too, and it does not set `AgentSection`: it gets no extension members.

Nothing here uses reflection, so the section works under NativeAOT and trimming. The OpenAPI document lists the sections a host registered; the checked-in TypeScript client is generated from a host that loads none, so it does not describe them, and a client sends a section it does not know as JSON.

## Two Component Tiers

A harness or middleware receives its settings in one of two ways, decided by the record.

A record with no `[RunConfig]` member cannot change per run, so the component takes it directly:

```csharp
public sealed class IndexHarness(IndexSettings settings)
{
    [AIFunction]
    public string Describe() => $"Index {settings.Name}";
}
```

A record with any `[RunConfig]` member is taken as `IConfig<T>` and read where it is used, because a harness or middleware is built once and serves many runs:

```csharp
public sealed class SearchHarness(IConfig<SearchSettings> settings, ISearchClient client)
{
    [AIFunction]
    public Task<string> Search(string query, FunctionExecutionContext context)
        => client.SearchAsync(query, settings.For(context).MaxResults);
}
```

`settings.For(context)` is this run's effective value. `settings.AgentDefaults` is the agent's value, for constructors and for start and stop hooks, which have no run. Taking a record that has `[RunConfig]` members directly is the compile error `HPDCFG020`: the component would read the agent's value and ignore every run.

A global middleware works the same way:

```csharp
[Middleware("rateLimit")]
public sealed class RateLimitMiddleware(IConfig<RateLimitConfig> config) : IAgentMiddleware
{
    public Task BeforeFunctionAsync(BeforeFunctionContext context, CancellationToken cancellationToken)
    {
        var current = config.For(context);
        return Task.CompletedTask;
    }
}

runConfig.Middlewares
    .For<RateLimitMiddleware>()
    .Override(new RateLimitConfig { RequestsPerMinute = 20 });
```

See [Configure A Tool Harness](../tools/configure-a-tool-harness.md), [Configure A Harness Per Run](../tools/configure-a-harness-per-run.md) and the [Component Configuration Reference](../../reference/harness-configuration.md).
