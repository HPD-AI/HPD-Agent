# Runtime Provider Selection And Authentication

An HPD agent is reusable behavior plus optional defaults. A run can replace the
complete configuration of any client family, so one agent can switch providers and
models between concurrent invocations.

## Configure An Optional Default

`AgentConfig` provider methods are the shortest way to define an agent default:

```csharp
var assistant = new AgentConfig()
    .WithAnthropic("claude-sonnet-4-5");
```

The method records a `ChatClientConfig` on the definition; neither it nor
`AgentRuntimeBuilder.BuildAsync()` resolves a credential or creates an SDK client.
An agent may also be defined without a chat default:

```csharp
await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", new AgentConfig { Name = "Assistant" })
    .BuildAsync();
```

That agent must receive a chat selection at run time or inherit one through an
explicit orchestration policy.

## Override Chat Per Run

`AgentRunConfig.Clients.Chat` is a `ChatClientConfigOverrides`. It changes the members it names for this run:

```csharp
using HPD.Agent;
using HPD.Agent.Providers;

await runtime.RunAsync("Use OpenAI", runConfig: new AgentRunConfig
{
    Clients = new AgentClientsConfigOverrides
    {
        Chat = new ChatClientConfigOverrides
        {
            Provider = new ProviderReference { Key = "openai" },
            ModelName = "gpt-5-mini",
            Temperature = 0.2,
            MaxOutputTokens = 2048
        }
    }
});

await runtime.RunAsync("Use Anthropic", runConfig: new AgentRunConfig
{
    Clients = new AgentClientsConfigOverrides
    {
        Chat = new ChatClientConfigOverrides
        {
            Provider = new ProviderReference { Key = "anthropic" },
            ModelName = "claude-sonnet-4-5"
        }
    }
});
```

There are no top-level provider/model/chat convenience aliases. A member the run
leaves out is inherited from the agent, so `new ChatClientConfigOverrides { Temperature = 0.2 }`
changes only the temperature. An explicit `null` clears a nullable member, and `Resets`
(`Resets = ["/modelName"]`) gives a member back to the agent's value. When the run's
`Provider` differs from the agent's, the agent's `Endpoint`, `CustomHeaders`,
`ProviderConfig` and `ProviderOptions` are dropped for the run: a new provider starts
from its own defaults.

Portable properties such as temperature and maximum output tokens share this object
with selection because they all describe the same effective chat client. A borrowed
in-process client can be supplied through `ChatClientConfig.Override` on the
definition; it is process-local and is not disposed by HPD. A client's `Middleware` is
definition only, and a run that names it is refused.

A run's `Clients.Chat` selection does not replace a process-local chat client on the
agent's definition (`WithChatClient(...)`): the definition's client wins. Per-run
provider selection applies to agents whose chat client comes from a provider.

## Typed Provider Configuration

Provider packages may add two typed payloads:

- `ProviderConfig` affects reusable SDK-client construction and caching.
- `ProviderOptions` affects chat requests made with that selected provider.

For example, Anthropic request options remain attached to the Anthropic selection:

```csharp
var chat = new ChatClientConfig
{
    Provider = new ProviderReference { Key = "anthropic" },
    ModelName = "claude-sonnet-4-5",
    ProviderOptions = new AnthropicChatRequestOptions
    {
        ThinkingBudgetTokens = 4096
    }
};
```

The provider key and typed payload must agree. HPD fails with a configuration error
when they contradict each other; it never silently ignores provider-specific data.
When a run switches providers, the agent's provider-bound members (`Endpoint`,
`CustomHeaders`, `ProviderConfig`, `ProviderOptions`) are dropped for that run, so the
run gives the new provider's own. In C#, a run gives a typed payload with
`ChatClientConfigOverrides.ProviderOptions`, or reads a whole `ChatClientConfig` as a run
layer with `ChatClientConfigOverrides.FromDefinition(chat)`:

```csharp
var run = new AgentRunConfig
{
    Clients = new AgentClientsConfigOverrides
    {
        Chat = ChatClientConfigOverrides.FromDefinition(chat)
    }
};
```

`ProviderConfig`, `ProviderOptions` and `Override` are process-local payloads: they are
not part of the JSON run document, its schema or the TypeScript client, and a run
document that names one is refused with `override_member_not_readable`.

## JSON And YAML

In an agent definition, JSON and YAML use the same family shape as C#. Portable fields
and typed provider payloads remain siblings. (A run document's `clients` section takes
the portable members only: it has no `providerConfig` or `providerOptions`.)

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "anthropic"
      },
      "modelName": "claude-sonnet-4-5",
      "temperature": 0.2,
      "providerConfig": {},
      "providerOptions": {
        "thinkingBudgetTokens": 4096
      }
    }
  }
}
```

```yaml
clients:
  chat:
    provider:
      key: anthropic
    modelName: claude-sonnet-4-5
    temperature: 0.2
    providerConfig: {}
    providerOptions:
      thinkingBudgetTokens: 4096
```

Provider profiles can supply reusable provider-owned payloads. The outer profile key
is explicit because `providerProfiles` is an array of provider/backend baselines:

```yaml
providerProfiles:
  - providerKey: anthropic
    backendKey: platform
    clients:
      chat:
        providerOptions:
          thinkingBudgetTokens: 4096
```

Use `HpdAgentConfigSerializer` with the generated composition. Plain source-generated
serialization cannot bind interface-typed provider payloads by itself.

## Static Credentials

With no explicit authentication selection, the provider resolves its canonical
secret through `ISecretResolver`, such as `openai:ApiKey` or
`anthropic:ApiKey`. Environment aliases, application configuration, and registered
secret sources continue to participate in that resolver chain.

The fluent provider overload accepts a literal in-process key. It copies the
characters into an `ExplicitApiKeyProviderAuthentication.FromLiteral(...)` selection,
a process-local part of the definition. The runtime registers the copy in its secret
registry when it builds the agent and clears it when the runtime is disposed. The key
is never serialized, so a definition that carries one cannot be stored:

```csharp
var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini", apiKey: temporaryKey);
```

For a portable key reference, select the secret-resolver key rather than the
secret value:

```csharp
await runtime.RunAsync("Use work", runConfig: new AgentRunConfig
{
    Clients = new AgentClientsConfigOverrides
    {
        Chat = new ChatClientConfigOverrides
        {
            Provider = new ProviderReference
            {
                Key = "openai",
                Authentication = new ApiKeyProviderAuthentication
                {
                    SecretKey = "openai:work:ApiKey"
                }
            },
            ModelName = "gpt-5-mini"
        }
    }
});
```

Only the secret key is serialized. The receiving host must install an
`ISecretResolver` that can resolve it.

To select a process-local key in a later run, create the selection yourself, put it on
the definition so the runtime registers it when it builds the agent, and attach the
same selection to the run:

```csharp
var authentication = ExplicitApiKeyProviderAuthentication.FromLiteral(temporaryKey);

var assistant = new AgentConfig()
    .WithOpenAI("gpt-5-mini", authentication);

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

await runtime.RunAsync("Use the explicit runtime credential", runConfig: new AgentRunConfig
{
    Clients = new AgentClientsConfigOverrides
    {
        Chat = new ChatClientConfigOverrides
        {
            Provider = new ProviderReference
            {
                Key = "openai",
                Authentication = authentication
            },
            ModelName = "gpt-5-mini"
        }
    }
});
```

Portable authentication also supports `OAuthProviderAuthentication` for a durable
provider account and `ExternalIdentityProviderAuthentication` for an SDK-native
identity registered by the host. Authentication values are never placed in
`ProviderConfig` or custom headers.

## Provider Composition And Serialization

Applications reference the provider packages they use and install the generated,
immutable composition:

```csharp
builder.Services.AddHpdGeneratedProviders();
```

The composition contains descriptors, factories, typed serialization contracts, and
secret aliases without module initializers or reflection scanning. Use
`HpdAgentConfigSerializer` with that `ProviderComposition` for JSON or YAML carrying
typed provider payloads. Hosted input-event and TUI boundaries must receive the same
composition so per-run payloads are preserved.

## Client Reuse And Ownership

Equivalent construction identities share a lazily created client. Provider, model,
authentication selection, endpoint, normalized headers, typed provider config,
and client-bound settings contribute to that identity. Request-only provider options
do not.

Concurrent first use is single-flight. Failed construction is evicted for retry,
cached clients are disposed with their owner, and explicitly overridden clients are
borrowed.

Provider OAuth account selection is part of `ProviderReference.Authentication`.
MCP OAuth remains a separate subsystem for MCP servers.

## Distributed Response Caching

`WithDistributedCaching(...)` wraps the selected chat client with Microsoft.Extensions.AI's
`DistributedCachingChatClient`. Cache the response only when the complete request is represented by
the model-visible messages and `ChatOptions`.

```csharp
var services = new ServiceCollection()
    .AddDistributedMemoryCache()
    .BuildServiceProvider();

var assistant = new AgentConfig()
    .WithOpenAI("gpt-5-mini")
    .WithDistributedCaching();

await using var runtime = await new AgentRuntimeBuilder()
    .WithServiceProvider(services)
    .AddAgent("assistant", assistant)
    .BuildAsync();
```

`WithDistributedCaching(...)` adds a chat client wrapper to the definition, a process-local
part that every agent built from the definition gets. Without an explicit cache, the wrapper
resolves `IDistributedCache` from the runtime's service provider.

The registered `IDistributedCache` owns expiration and storage policy. Pass an explicit cache
instance through the first argument or configure the wrapper through the second argument when the
application needs response coalescing, JSON settings, or additional cache-key values.

The cache stores model responses only. HPD still executes tools, applies middleware, commits thread
events, and publishes live observations when a model response comes from the cache.

Requests with `ConversationId`, background-response mode, or a continuation token bypass the cache.
Those requests depend on state held by the provider, so a serialized cached response is not enough
to reconstruct their execution semantics.
