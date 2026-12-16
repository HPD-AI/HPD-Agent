# The runtime and its agents

This pre-1.0 change separates the runtime from its agents. The runtime runs agents; an agent is a definition. `AgentRuntime`, built by `AgentRuntimeBuilder`, is one per application or hosted runtime and answers every runtime-wide question. An agent is an `AgentConfig`, configured with its own `With...` methods and registered with `AddAgent(id, config)`. `AgentBuilder` is removed, and `Agent` is internal. It is breaking; there are no aliases.

Before:

```csharp
var agent = await new AgentBuilder()
    .WithAgentId("assistant")
    .WithOpenAI("gpt-5-mini")
    .WithInstructions("Be concise.")
    .WithRetry()
    .WithFileSessionStore("./sessions")
    .WithAgentStore(new JsonAgentStore("./agents"), persistOnBuild: false)
    .BuildAsync();

using var output = agent.Subscribe<TextDeltaEvent>(evt => Console.Write(evt.Text));
var result = await agent.RunAsync("Hello");
var definitions = await agent.Definitions.ListAsync();
```

After:

```csharp
var assistant = new AgentConfig()
    .WithOpenAI("gpt-5-mini")
    .WithInstructions("Be concise.")
    .WithRetry();

await using var runtime = await new AgentRuntimeBuilder()
    .WithFileSessionStore("./sessions")
    .WithAgentStore(new JsonAgentStore("./agents"))
    .AddAgent("assistant", assistant)
    .BuildAsync();

using var output = runtime.Subscribe<TextDeltaEvent>(evt => Console.Write(evt.Text));
var result = await runtime.RunAsync("Hello");
var definitions = await runtime.Agents.ListAsync();
```

Moving code is replacing `new AgentBuilder()` with `new AgentConfig()`, keeping the agent's calls on it, and moving the runtime-wide calls to `AgentRuntimeBuilder`. Each `AgentConfig` method keeps the name and parameters of the builder method it replaces unless the tables below say otherwise. See [The Runtime And Its Agents](../concepts/runtime-and-agents.md).

## Builder methods

### To `AgentConfig`: one agent's definition

Each method sets members of the definition and returns the same `AgentConfig`.

| `AgentBuilder` | `AgentConfig` |
| --- | --- |
| `WithName`, `WithInstructions` | Same name and parameters |
| `WithProvider` (all three overloads, including the literal `ReadOnlySpan<char> apiKey`) | Same. A literal key is `ExplicitApiKeyProviderAuthentication.FromLiteral`, a process-local part of the definition |
| Provider shorthands: `WithAnthropic`, `WithAzureAI`, `WithAzureOpenAI`, `WithBedrock`, `WithCerebras`, `WithCohere`, `WithCohereEmbeddings`, `WithDashScope`, `WithDashScopeEmbeddings`, `WithDeepInfra`, `WithDeepSeek`, `WithFireworks`, `WithGoogleAI`, `WithGroq`, `WithHuggingFace`, `WithHyperbolic`, `WithLMStudio`, `WithMiniMax`, `WithMistral`, `WithMoonshot`, `WithNebius`, `WithNscale`, `WithNvidiaNim`, `WithOVHcloud`, `WithOllama`, `WithOnnxRuntime`, `WithOpenAI`, `WithOpenAIRealtime`, `WithOpenRouter`, `WithPerplexity`, `WithReplicateImageGeneration`, `WithSambaNova`, `WithScaleway`, `WithSiliconFlow`, `WithTogether`, `WithTogetherEmbeddings`, `WithVenice`, `WithXai`, `WithZai` | Same names and parameters, in the same provider packages |
| `*ChatRequestOptions`: `WithAnthropicChatRequestOptions`, `WithCohereChatRequestOptions`, `WithDashScopeChatRequestOptions`, `WithHuggingFaceChatRequestOptions`, `WithMistralChatRequestOptions`, `WithMoonshotChatRequestOptions`, `WithOllamaChatRequestOptions`, `WithOnnxRuntimeChatRequestOptions`, `WithTogetherChatRequestOptions` | Same |
| Audio providers: `WithElevenLabsSpeechToText`, `WithElevenLabsTextToSpeech`, `WithOpenAISpeechToText`, `WithOpenAITextToSpeech`, `WithSileroVoiceActivity` | Same |
| `WithOpenAICodex(model, accountId, storeKey)` | Same |
| `WithOpenAICodex(model, accountId, httpClient, ...)` and `WithOpenAICodex(model, accountId, experimentalOptions, ...)` | `AgentConfig.WithOpenAICodex(model, accountId, storeKey)` plus `AgentRuntimeBuilder.WithOpenAICodexExperimentalOAuth(httpClient, ...)` or `(experimentalOptions, ...)` |
| `WithHuggingFaceOAuth(model, accountId, clientId, httpClient, storeKey, endpoint, timeProvider)` | `AgentConfig.WithHuggingFaceOAuth(model, accountId, storeKey, endpoint)` plus `AgentRuntimeBuilder.WithHuggingFaceOAuth(clientId, httpClient, timeProvider)` |
| `WithChatClient`, `WithOptionsConfiguration`, `WithDistributedCaching` | Same. Process-local parts that reach every agent the runtime builds from the definition |
| `UseChatClientMiddleware`, `UseEmbeddingGeneratorMiddleware`, `UseHostedFileClientMiddleware`, `UseImageGeneratorMiddleware`, `UseRealtimeClientMiddleware`, `UseSpeechToTextClientMiddleware`, `UseTextToSpeechClientMiddleware` | Same. Process-local, per family (`Clients.{Family}.Middleware`) |
| `WithNativeFunction` | Same. Process-local (`AgentConfig.Functions`) |
| `WithTool<T>(functionName, context)`, `WithTool(Type, functionName, context)` | Same. `functionName` is a bare function name |
| `WithTool(string "Harness.function")` and the qualified `"Harness.function"` form of `WithTool<T>` | Removed. Use `WithTool<T>("function")` or `WithTool(typeof(T), "function")` |
| `WithToolHarness<T>()` (all three overloads), `WithToolHarness(Type)` | Same. The reference is `T`'s exact activation identity; an instance passed to `WithToolHarness<T>(instance)` is process-local |
| `WithToolHarnessOverride`, `ConfigureHarnessCollapsing`, `WithoutHarnessCollapsing` | Same. References match exact activation identities only |
| `AddCapabilitySource`, `WithMcp`, `WithMcpContent`, `WithMcpOptions`, `WithOpenApi` | Same. Their sources and options are process-local parts of the definition, so every agent built from it gets them |
| `WithRetry`, `WithCircuitBreaker`, `WithFunctionTimeout`, `WithErrorTracking`, `WithTotalErrorThreshold`, `WithErrorFormatting`, `WithPIIProtection`, `WithImageHandling` | Same. They write the definition only; the runtime derives each middleware from the agent's definition when it builds that agent |
| `WithFunctionRetryStrategy(name, strategy)`, `WithModelRetryStrategy(name, strategy)`, `WithErrorDetector(name, detector)`, `WithExternalPIIDetector(name, detector)` | `WithFunctionRetryStrategy(strategy)`, `WithModelRetryStrategy(strategy)`, `WithErrorDetector(detector)`, `WithExternalPIIDetector(detector)`: no name; process-local members on `Resilience` and `Privacy` |
| `RequirePermissionFor`, `DisablePermissionFor`, `ClearPermissionOverride` | Same. Data in `AgentConfig.Permissions.Overrides`, read from the calling agent's definition |
| `WithMiddleware<T>(config)` (a middleware that takes settings) | Same. A `MiddlewareReference` in the definition |
| `WithTavilyWebSearch()`, `WithTavilyWebSearch(configure)`, `WithDefaultWebSearchProvider` | Same. The Tavily key is the secret `Tavily:ApiKey`, or the name given to `WithApiKeySecret` |
| `WithAudio`, `WithAudioRuntimeAttachment`, `WithLiveKitAudioTransport`, `WithManagedLiveKitAudio` | Same. The attachment, transport, and managed session are process-local parts of the definition |
| `WithReasoning`, `WithReasoningInModelHistory`, `WithMaxFunctionCallTurns`, `WithContinuationExtensionAmount`, `WithCompaction`, `WithBackgroundResponses`, `WithValidation`, `WithErrorHandling`, `WithUserQuestions`, `WithParentCommunication`, `WithGoals`, `WithPlanMode` | Same |

### To `AgentRuntimeBuilder`: what every agent shares

| `AgentBuilder` | `AgentRuntimeBuilder` |
| --- | --- |
| `BuildAsync()` | `BuildAsync()`, returning `AgentRuntime`. There is no synchronous `Build()` |
| `new AgentBuilder(ProviderComposition)` | `new AgentRuntimeBuilder(ProviderComposition)` |
| `WithSessionStore` (three overloads), `WithFileSessionStore`, `WithInMemorySessionStore`, `WithContentStore`, `WithSkillStore` | Same |
| `WithAgentStore(store)`, `WithAgentStore(path)` | Same |
| `WithAgentStore(store, persistOnBuild)`, `WithAgentStore(store, Action<AgentStoreOptions>)`, `WithAgentStore(path, persistOnBuild)` | Removed with `AgentStoreOptions.PersistOnBuild`. Code agents are never stored; write a copy with `runtime.Agents.CreateAsync(id, config)` |
| `WithServiceProvider`, `WithProviderRegistry`, `WithSecretResolver`, `AddSecretResolver`, `AddProviderExternalIdentity`, `AddProviderAuthenticationStrategy`, `AddProviderAuthorizationStore` | Same |
| `WithLogging`, `WithTelemetry`, `WithTracing` | Same |
| `WithEventSubscription`, `WithEventComposition`, `WithEventApplicationIdentity`, `WithEventDurability` (three overloads), `WithEventDurabilityPolicy` | Same |
| `WithMiddleware(instance)`, `WithMiddleware<T>()`, `WithMiddlewares`, `ReplaceMiddleware<T>`, `InsertMiddlewareBefore<T>`, `MoveMiddlewareToStart<T>`, `RemoveMiddleware<T>` | Same. Shared instances run for every agent; a middleware an agent's definition declares or implies takes the place of a shared one of the same type for that agent |
| `WithPermissions`, `WithSandbox`, `WithClientTools` | Same. The permission middleware reads the calling agent's overrides |
| `AddEvaluator`, `UseScoreStore`, `UseEvaluationJudgeConfig`, `AddAnnotationQueue`, `WithEvalJudgeTraceCapture` | Same |
| `WithToolHarnessCatalogFrom<T>`, `WithStateAssembly`, `WithToolSerializerOptions`, `WithRuntimeRunConfig`, `WithDefinitionValidationLimits` | Same |
| | Added: `AddAgent(id, config, isDefault)`, `AddAgent(id, LoadedAgentConfig, isDefault)`, `WithInputComposition`, `WithProviderModelCatalog`, and `WithModelsDev(catalog, mappings)` from `HPD-Agent.ModelsDev` |

### Removed

| Before | After |
| --- | --- |
| `AgentBuilder`, `AgentBuilder.Create()`, `new AgentBuilder(config)` | `new AgentConfig()` for the agent, `new AgentRuntimeBuilder()` for the runtime |
| `AgentBuilder.FromFile(path)`, `new AgentBuilder(path)`, `AgentConfig.BuildFromFileAsync(path)`, `AgentConfig.BuildFromFile(path)` | `AddAgent(id, HpdAgentConfigSerializer.ReadFileWithSource(path)!)`, then `BuildAsync()` |
| `WithAgentId(id)` | The `id` argument of `AddAgent` |
| `AgentFactory.CreateAsync(config)` | `runtime.Agents.CreateAsync(id, config)` for a stored agent, or `AddAgent(id, config)` for a code agent |
| `WithAPIConfiguration(configuration)` | `AddSecretResolver(new ConfigurationSecretResolver(configuration))`, or `WithSecretResolver(...)` to resolve from that configuration alone |
| `FinalizeWebSearch()` | Removed; `WithTavilyWebSearch(...)` adds the harness with its connector directly |
| `AgentBuilder.Config`, `.Middlewares`, `.ServiceProvider`, `.Configuration`, `.SecretResolver`, `.Logger`, `.ClientToUse`, `.AgentName` | Removed. Read the definition from `runtime.Agents.GetAsync(id)` and the composition from `runtime.Composition`; `AgentRuntimeBuilder.ProviderRegistry` remains |
| `AgentConfigSnapshot` | `AgentConfig.Clone()` (process-local parts kept by reference; `Clone()` is removed, see [One Definition Per Setting](one-definition-per-setting.md)) and `AgentConfig.ToPortable()` (throws `RuntimeOnlyProviderConfiguration` when one is set) |
| `AgentPolicyExtensionRegistry` and named policy references | Process-local strategy members on `Resilience` and `Privacy` |

## `Agent` to `AgentRuntime`

`Agent` is internal and means one built definition. The runtime builds each agent the first time it runs or is inspected.

| `Agent` | `AgentRuntime` |
| --- | --- |
| `RunAsync(AgentInputEvent, ...)`, `RunAsync(string, sessionId, threadId, agentId, runConfig, ...)`, `RunAsync<TEvent>(struct)`, `RunStructuredAsync<T>` (both) | Same. The input names its agent (`agentId:` or `AgentInputEvent.AgentId`); none runs the default agent |
| `Subscribe` and `SubscribeStruct` (every overload), `GetPendingRequests` | Same. A runtime subscription observes every agent the runtime runs |
| `Definitions` (`AgentDefinitions`), `AgentDefinitionInfo` | `Agents` (`AgentDefinitions`), returning `AgentDefinition(Id, Source, Config, ProcessLocal)` with `CreatedAt`, `UpdatedAt`, `Owner`, `Metadata`, `IsDefault`, `IsEditable` |
| `Executions`, `Content`, `SessionStore` | Same. `ThreadExecution` gains `Models` |
| | Added: `Composition` (`Providers`, `ToolHarnesses`, `Middleware`, `Events`, `Inputs`) |
| `CreateSessionAsync`, `SaveSessionAsync`, `DeleteSessionAsync`, `CreateThreadAsync`, `DeleteThreadAsync`, `RestoreThreadAsync`, `ForkThreadAsync` (four overloads), `GetThreadGraphAsync` | Same |
| `ListOperations`, `SupplyOperationInputAsync` | Same, across every built agent |
| `InspectCapabilitiesAsync()`, `RefreshCapabilitiesAsync()` on one agent | `InspectCapabilitiesAsync(agentId)`, `RefreshCapabilitiesAsync(agentId)`. A build failure is `AgentBuildFailedException` |
| `DisposeAsync` | Same: stops the shared middleware and disposes every built agent and what the runtime owns |
| `Config`, `AgentId`, `Name`, `SystemInstructions`, `ProviderKey`, `ModelId`, `BaseClient`, `Metadata`, `DefaultOptions`, `Middlewares`, `AgentMetadata`, `CapabilityEpoch`, `Agent.RootAgent` | Internal. Read a definition through `runtime.Agents.GetAsync(id)` |

## Process-local parts and definitions

| Before | After |
| --- | --- |
| Live parts given to the builder (`WithChatClient`, `WithNativeFunction`, client middleware, `WithOptionsConfiguration`) reached only the root agent | They live on the definition; every agent the runtime builds from it gets them |
| `ProcessLocalAttribute` | Added. Marks the members the serializer refuses, `Clone()` keeps by reference, and `AgentDefinition.ProcessLocal` describes |
| | Added: `ProcessLocalPart(Path, Kind, Description, Details)` and `ProcessLocalPartKinds` |
| | Added: `AgentDefinitionProcessLocalException` (`agent_definition_process_local`), thrown by `CreateAsync` and `UpdateAsync` for a definition with process-local parts; `Validate` reports the same errors first |
| | Added: `AgentCompositionErrorCodes`: `agent_provider_unknown`, `agent_provider_family_unsupported`, `agent_harness_unknown`, `agent_harness_function_unknown`, `agent_middleware_unknown` |
| | Added: `ThreadExecution.Models` (`ThreadExecutionModel(ProviderKey, ModelId)`) |

## Hosting

| Before | After |
| --- | --- |
| `HPDAgentHost(Agent ...)`, `HPDAgentHost.Agent` | `HPDAgentHost(AgentRuntime runtime, ...)` or `HPDAgentHost(name, Func<CancellationToken, Task<AgentRuntime>> build, ...)`; `HPDAgentHost.Runtime` |
| `AddHPDAgent`, `AddHPDAgentFromFile`, `AddHPDAgentFromConfiguration` | `AddHPDAgentRuntime(name, Action<AgentRuntimeBuilder>)`; see [`AddHPDAgent` to `AddHPDAgentRuntime`](#addhpdagent-to-addhpdagentruntime) |
| `WorkflowHostBinding.ConfigureAgent(identity, AgentBuilder)` | `ConfigureAgent(WorkflowNodeIdentity, AgentConfig)` and `ConfigureRuntime(string workflowName, AgentRuntimeBuilder)` |
| `MultiAgent.AddAgent(id, Agent, ...)` with a prebuilt agent | Removed. `MultiAgent.AddAgent(id, AgentConfig, ...)` |
| `MultiAgent.AddAgent(id, Action<AgentBuilder>, ...)` | `MultiAgent.AddAgent(id, Action<AgentConfig>, ...)` |
| The TUI's `InMemoryAgentTuiRuntime(Agent, ...)` | `InMemoryAgentTuiRuntime(AgentRuntime, ...)`; it lists and changes agents through `runtime.Agents`. `AgentTuiAgentInfo` gains `Source` |
| `RunEvals` and `RedTeamRunner` taking an `Agent` | They take an `AgentRuntime` |

### `AddHPDAgent` to `AddHPDAgentRuntime`

`AddHPDAgent` hosted one runtime per name but had an agent's shape: the name was both the runtime's key and its default agent's id, and a code agent was required. `AddHPDAgentRuntime` takes the runtime recipe only. Agents come from the recipe's `AddAgent(...)` calls under the usual default-agent rule, and the name is only the key `MapHPDAgent(name)` and keyed services select the runtime by.

```csharp
// Before
builder.Services.AddHPDAgent("support", assistant, runtime => runtime
    .WithFileSessionStore("./data")
    .AddAgent("planner", planner));

// After
builder.Services.AddHPDAgentRuntime("support", runtime => runtime
    .WithFileSessionStore("./data")
    .AddAgent("assistant", assistant, isDefault: true)
    .AddAgent("planner", planner));
```

| Before | After |
| --- | --- |
| `AddHPDAgent(name, definition, configure?, transport?)` | `AddHPDAgentRuntime(name, runtime => runtime.AddAgent(id, definition)..., transport?)`. The recipe is required |
| `AddHPDAgent(definition, configure?, transport?)` (unnamed; agent id `default`) | `AddHPDAgentRuntime(runtime => runtime.AddAgent(id, definition)..., transport?)`. The agent id is the one you register |
| `AddHPDAgentFromFile(name, path, configure?, transport?)` | `AddHPDAgentRuntime(name, (services, runtime) => runtime.AddAgent(id, HpdAgentConfigSerializer.ReadFileWithSource(path, services.GetRequiredService<ProviderComposition>())!))`; a file without provider-specific payloads can use `ReadFileWithSource(path)` in the plain recipe |
| `AddHPDAgentFromConfiguration(name, section, configure?, transport?)` | `AddHPDAgentRuntime(name, (services, runtime) => runtime.AddAgent(id, HpdAgentConfigSerializer.Deserialize(section, services.GetRequiredService<ProviderComposition>())!))` |
| The registration name was the default agent's id (`default` for the unnamed registration) | The name is not an agent id. An input naming it returns `404` unless an agent has that id |
| A hosted runtime always had a code agent | A recipe can register none. That runtime serves only stored agents, has no default agent, and an input or fork that names no agent returns `400 AgentIdRequired` |
| | Added: `AddHPDAgentRuntime(name, Action<IServiceProvider, AgentRuntimeBuilder>, transport?)` and its unnamed overload, for recipes that read application services |
| | Added: `HpdAgentConfigSerializer.Deserialize(IConfiguration, ProviderComposition)` |
| An input that named no agent in a runtime without a default threw `InvalidOperationException` | It throws `NoDefaultAgentException`, an `InvalidOperationException` |

## HTTP and clients

| Before | After |
| --- | --- |
| `GET /agents` returned `AgentSummaryDto[]`; `GET /agents/{id}`, `POST /agents`, `PATCH /agents/{id}` returned `StoredAgentDto` | Every agent route returns `AgentDefinitionDto`: `id`, `source` (`Code` or `Stored`), `config`, `processLocal` (`path`, `kind`, `description`, `details`), `isDefault`, `isEditable`, and `createdAt`, `updatedAt`, `owner`, `metadata`. The name is `config.name`; the list returns full definitions |
| A refused definition was `400` with its errors under `config` | `400` with validation errors keyed by code (`agent_definition_process_local` and the five composition codes), each naming its definition path; errors without a code stay under `config` |
| `PATCH` and `DELETE` on a code agent's id returned `400` | `POST`, `PATCH`, and `DELETE` on a code agent's id return `409` with `code: agent_definition_read_only`. A taken stored id is `409 agent_definition_exists`; a stale update is `409 agent_definition_changed` |
| `GET /event-catalog`, read from the host registry, durability as a number | `GET /composition/events`, read from the runtime's composition, durability as its name (`Durable`) |
| `GET /input-catalog` | `GET /composition/inputs` |
| | Added: `GET /composition/providers`, `GET /composition/harnesses`, `GET /composition/middleware` (OpenAPI tag `Composition`; `MapComposition`, on by default) |
| `ThreadExecutionDto` | Gains `models`: `[{ providerKey, modelId }]` |
| `AgentConfigUpdate` | Gains `planMode`, `permissions`, and `imageHandling`, each clearable |
| TypeScript `client.agents.list()` returned `AgentSummaryDto[]`; `get`, `create`, `update` returned `StoredAgentDto` | They return `AgentDefinitionDto` |
| | Added: TypeScript `client.composition.providers()`, `.harnesses()`, `.middleware()`, `.events()`, `.inputs()`; C# `client.Composition` |
| `HpdApiError.code` read the problem `type` | It reads the problem's `code` extension first |

## Studio

Studio reads agents, harnesses, and providers through the public client. Code and stored agents list together with their source; a code agent shows its portable settings and process-local parts read-only and can be duplicated as a stored agent. Stored agents are created, edited, and deleted through `client.agents`, with validation errors shown on their paths. A Providers page lists each provider's families, models, and secret names, and chat sends a per-message provider and model and labels each run with its models. Studio's server operations `agent.list`, `agent.get`, `agent.create`, `harness.list`, `harness.get`, `function.get`, and `function.action.get` are removed, with the static registry scan and the `unresolved:` harness entries.

## Behavior you will notice

- **`BuildAsync()` builds no agent.** It fixes the composition, registers the code agents, validates each definition, and runs the shared middleware's start hooks once. Each agent is built on first use, so a construction failure, such as a provider rejecting its options or a missing harness dependency, surfaces on the first `RunAsync` (unchanged) or `InspectCapabilitiesAsync` (`AgentBuildFailedException`), not at `BuildAsync()`.
- **Definition mistakes fail at `BuildAsync()` or on save.** A provider, harness, harness function, or middleware the runtime's composition does not have is refused for a code agent at `BuildAsync()` and for a stored agent on `CreateAsync` and `UpdateAsync`, with a code, the path, and the closest valid name. An unknown provider in a definition no longer waits for a run to fail; a run that selects one through `runConfig.clients` still fails with the `provider.not_registered` setup diagnostic.
- **Providers come from the generated composition.** The providers a runtime can use are those of the application's generated provider composition, one per referenced provider package, read by `runtime.Composition.Providers`.
- **Harness references are exact.** A definition names a harness by its activation identity (`Assembly:Namespace:Name`). Class names and case-insensitive matches are refused with `agent_harness_unknown` and a "Did you mean" suggestion. Run-config harness overrides still accept a unique class name.
- **Code agents are never stored.** Building no longer writes the root definition to the agent store, with or without a configured store.
- **One agent's settings stay with that agent.** Retry, circuit breaker, timeouts, error formatting and tracking, PII protection, image handling, and permission overrides configured on one definition no longer run for every agent of the runtime. A stored agent with the same settings gets the same parts as a code agent.
- **The default agent is explicit.** The only code agent is the default; with several, exactly one is registered with `isDefault: true`. A runtime with no code agents has no default, and every input names its agent.
- **A hosted runtime's name is not an agent id.** `AddHPDAgentRuntime` registers no agent of its own, so a hosted client that named the registration name as its agent, or relied on the unnamed registration's `default` agent, names the id its recipe registers. Without a configured scope, the hosted TUI starts on the runtime's default agent, read from `GET /agents`.
- **A definition without a name takes its id.** An agent whose `Name` is unset carries its agent id as its name.
- **Workflow node ids are agent ids.** A workflow builds one runtime on its first execution and registers every node definition under its node id; the first node is the default.
- **Subagents run on the parent's runtime.** `SubAgent.FromConfig` registers its definition as a code agent; `SubAgent.FromAgentId` names any agent the runtime knows, a code agent or a stored agent, checked when the parent agent is built.
- **Smaller changes.** Strategies set with `WithFunctionRetryStrategy` and the others take effect when their section is enabled. `WithRetry` can be called more than once. `WithDefaultWebSearchProvider` must name a configured provider. Duplicate harness middleware overrides are refused when they are registered. Override clients of families other than chat follow their `ClientOverride` ownership.
