# Anthropic

The Anthropic provider uses provider key `anthropic` and the `HPD-Agent.Providers.Anthropic` package. `ModelName` is a Claude model id.

Set an API key:

```bash
export ANTHROPIC_API_KEY="..."
```

Use fluent setup first:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Anthropic;

var assistant = new AgentConfig()
    .WithAnthropic(model: "claude-3-5-sonnet-latest");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Write one sentence about Anthropic setup.");
Console.WriteLine(result.Text);
```

The equivalent `Clients.Chat` shape is:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "anthropic"
      },
      "modelName": "claude-3-5-sonnet-latest"
    }
  }
}
```

The default endpoint is Anthropic's API. Set `Endpoint` explicitly in `ChatClientConfig` when you need a custom Anthropic base URL; `ANTHROPIC_ENDPOINT` is not a source-registered alias.

## Runtime Chat Options

Use HPD `ChatClientConfig` for normal model-call behavior. Agent-level defaults belong in `AgentConfig.Clients.Chat`; per-run overrides belong in `AgentRunConfig.Clients.Chat` (`ChatClientConfigOverrides`, which changes only the members it names).

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Anthropic;
var assistant = new AgentConfig()
    .WithAnthropic(model: "claude-3-5-sonnet-latest");
```

Use `AgentRunConfig.Clients.Chat.Provider.Key` and `ModelName` for selection. Use runtime chat options for temperature, top-p, max output tokens, stop sequences, response format, tools, tool mode, seed, and generic reasoning options.

## Anthropic Chat Request Options

Use `AnthropicChatRequestOptions` for Anthropic-only request properties:

| Option | Purpose |
| --- | --- |
| `ServiceTier` | Sets Anthropic request service tier, such as `auto` or `standard_only`. |
| `ThinkingBudgetTokens` | Sets an exact Anthropic extended-thinking token budget. Use generic `ChatClientConfig.Reasoning` for normal reasoning control. |
| `ThinkingDisplay` | Controls Anthropic thinking display, such as `summarized` or `omitted`, when using `ThinkingBudgetTokens`. |
| `CacheControl` | Adds Anthropic prompt-cache markers to supported text content blocks. |

`CacheControl` has its own options:

| Option | Purpose |
| --- | --- |
| `SystemMessages` | Applies Anthropic prompt-cache control to system-message text blocks. |
| `LastUserMessage` | Applies Anthropic prompt-cache control to text blocks on the final user message in the request. |

Cache TTL values are `FiveMinutes` (`5m` in JSON) and `OneHour` (`1h` in JSON).

In C#:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Anthropic;

var assistant = new AgentConfig()
    .WithAnthropic(model: "claude-3-5-sonnet-latest")
    .WithAnthropicChatRequestOptions(anthropic =>
    {
        anthropic.ServiceTier = AnthropicServiceTier.Auto;
        anthropic.CacheControl = new AnthropicCacheControlConfig
        {
            SystemMessages = AnthropicCacheTtl.OneHour,
            LastUserMessage = AnthropicCacheTtl.FiveMinutes
        };
    });
```

Per run:

```csharp
var chat = new ChatClientConfig
{
    Provider = new HPD.Agent.Providers.ProviderReference { Key = "anthropic" },
    ModelName = "claude-3-5-sonnet-latest",
    Reasoning = new ReasoningOptions
    {
        Effort = ReasoningEffort.High
    }
}.UseAnthropicChatRequestOptions(new AnthropicChatRequestOptions
{
    ServiceTier = AnthropicServiceTier.Auto,
    ThinkingBudgetTokens = 4096,
    ThinkingDisplay = AnthropicThinkingDisplay.Summarized
});

var runConfig = new AgentRunConfig
{
    Clients = new AgentClientsConfigOverrides
    {
        Chat = ChatClientConfigOverrides.FromDefinition(chat)
    }
};
```

In stored config, put Anthropic request options in the typed `providerOptions` payload, not in `ProviderConfig`:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "anthropic"
      },
      "modelName": "claude-3-5-sonnet-latest",
      "providerOptions": {
        "serviceTier": "auto",
        "thinkingBudgetTokens": 4096,
        "thinkingDisplay": "summarized",
        "cacheControl": {
          "systemMessages": "1h",
          "lastUserMessage": "5m"
        }
      }
    }
  }
}
```

## Caveats

Runtime validation checks model and endpoint. Credentials are resolved lazily when a run first acquires this provider client; a missing credential fails that run, not `BuildAsync()`. Anthropic chat uses the Anthropic SDK's MEAI chat client.
