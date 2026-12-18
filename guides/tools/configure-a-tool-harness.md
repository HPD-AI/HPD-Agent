# Configure A Tool Harness

A configured tool harness receives a typed settings record. The source generator emits the binding, schema, validation path, JSON codecs, and per-run patch contract from that record. A record with run-changeable members is taken as `IConfig<T>`; one with none is taken directly (see [Add A Setting](../agents/add-a-setting.md#two-component-tiers)).

Use configuration when the whole harness needs behavior settings. Keep executable dependencies in ordinary constructor parameters; see [Inject Harness Dependencies](inject-harness-dependencies.md).

## Declare Settings

```csharp
using HPD.Agent;

[AgentConfig]
public sealed partial record SearchConfig : IConfigValidator
{
    [RunConfig(Combine.Replace)]
    public partial int MaxResults { get; init; } = 10;

    public partial string Endpoint { get; init; } = "https://search.example";

    public void Validate()
    {
        if (MaxResults < 1)
            throw new AgentRunConfigurationException(
                "SearchSettingsInvalid",
                "config.maxResults",
                "MaxResults must be positive.");
    }
}

public class SearchHarness(
    IConfig<SearchConfig> configuration)
{
    [AIFunction]
    public string Search(string query)
    {
        var settings = configuration.AgentDefaults;
        return $"{query}:{settings.MaxResults}:{settings.Endpoint}";
    }
}
```

The property initializers supply the library defaults. Settings members are `partial` properties with `init` accessors, so the generator can tell which ones a document or a run set. They use the supported shapes described below.

`[RunConfig(Combine.X)]` opts a member into the per-run patch contract and says how a run's value combines with the one beneath it. Members without it remain construction-only.

`IConfigValidator` is optional. It handles semantic rules that the generated type and shape checks cannot express. Throw `AgentRunConfigurationException` for a stable error code and property path.

## Configure In C#

```csharp
assistant.WithToolHarness<SearchHarness>(options => options
    .Configure(new SearchConfig
    {
        MaxResults = 20,
        Endpoint = "https://search.internal"
    }));
```

`.Configure(...)` writes a complete construction setting onto the harness reference in the definition, through the harness's generated contract. It replaces a setting the definition already holds for the same harness owner. Because the setting is JSON on the definition, it is kept when the definition is serialized or stored.

## Configure From YAML

The harness is named by its exact activation identity (`Assembly:Namespace:Name`):

```yaml
toolHarnesses:
  - name: MyApp:MyApp.Tools:SearchHarness
    config:
      maxResults: 20
      endpoint: https://search.internal
```

The equivalent JSON is:

```json
{
  "toolHarnesses": [
    {
      "name": "MyApp:MyApp.Tools:SearchHarness",
      "config": {
        "maxResults": 20,
        "endpoint": "https://search.internal"
      }
    }
  ]
}
```

String values are not coerced into numbers or booleans. Duplicate and unknown properties fail before the effective configuration is published.

## Precedence

```text
Library defaults
    → AgentConfig document
    → explicit WithToolHarness<T>(options => options.Configure(...))
    → per-run override
```

Document settings patch the library defaults. An explicit complete `.Configure(...)` value replaces the document value. Run settings are partial patches; see [Configure A Harness Per Run](configure-a-harness-per-run.md).

## Supported Settings Shape

A settings contract supports:

- strings;
- booleans, integer and floating-point numbers, and `decimal`;
- enums (camelCase strings in JSON);
- `TimeSpan`;
- nullable forms of those;
- nested `[AgentConfig]` records (groups that layer member by member);
- `[SettingsValue]` and `[SettingsJson]` records, replaced as one unit;
- `ImmutableArray<T>` of those, `ImmutableDictionary<string, string>?` and `ImmutableDictionary<string, object>?`.

A record holds at most 64 members. Arrays, mutable collections, and arbitrary object graphs are rejected, and so is a `[ProcessLocal]` member (`HPDCFG001`): a harness's settings travel as JSON.

The generator must run in the harness library. A referenced harness package must contain its generated settings metadata; older packages must be rebuilt.

## Read The Effective Configuration

`configuration.AgentDefaults` is the captured construction setting.

Tools should use `configuration.For(context)` when the harness has `[RunConfig]` members:

```csharp
[AIFunction]
public Task<string> Search(
    string query,
    FunctionExecutionContext context)
{
    var settings = configuration.For(context);
    return SearchAsync(query, settings.MaxResults, settings.Endpoint);
}
```

Resolve the snapshot once. Do not repeatedly read configuration after detaching background work.

## Related

- [Inject Harness Dependencies](inject-harness-dependencies.md)
- [Configure A Harness Per Run](configure-a-harness-per-run.md)
- [Inherit A Tool Harness](inherit-a-tool-harness.md)
- [Tool Harness Configuration Reference](../../reference/harness-configuration.md)
