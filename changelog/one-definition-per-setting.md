# One definition per setting

This pre-1.0 change is breaking; there are no aliases, shims or compatibility overloads.

Before, a setting that a run could change was written twice: once on the agent definition (`VoiceConfig`, `ToolOutputConfig`, ...) and again as a hand-written run copy (`VoiceRunConfig`, `ToolOutputRunPolicy`, ...), with a hand-written merge between them. The copies drifted: a member was missing, a merge forgot one, `Auto` meant "not set".

After, each setting is declared once. The members a run may change are marked `[RunOverridable]` on the definition, and the framework generates the `XxxOverrides` type, its layering, its strict JSON reader, its JSON schema and the TypeScript client from that one declaration. `AgentConfig` is an immutable record, and every builder returns a new definition.

See [Run Overrides](../guides/agents/configure-by-task.md#run-overrides).

## Run settings are generated overrides

| Removed | Use instead |
| --- | --- |
| `ToolOutputRunPolicy` | `ToolOutputConfigOverrides` (and `ContentRetrievalLimitsOverrides`) |
| `VoiceRunConfig` | `VoiceConfigOverrides` (with `VoiceTurnConfigOverrides` and the other sections); `VoiceConfig.With` is gone |
| `CompactionRunPolicy` | `CompactionConfigOverrides` |
| `CollapsingRunPolicy` | `CollapsingConfigOverrides` |
| `ToolGraphRunPolicy` | `ToolGraphConfigOverrides` |
| `AgentSecurityRunConfig`, `AgentSandboxRunConfig` | `AgentSecuritySettingsOverrides`, `AgentSandboxSettingsOverrides` |
| `SystemInstructionsRunConfig`, `AgentToolsRunConfig`, `AgentContextRunConfig`, `StreamingRunConfig` | `SystemInstructionsSettingsOverrides`, `AgentToolsSettingsOverrides`, `AgentContextSettingsOverrides`, `StreamingSettingsOverrides` |
| `GoalRunConfig`, `GoalPolicyOverrideConfig` | `GoalRunSettingsOverrides`, `GoalPolicyRunSettingsOverrides` |
| `AgentRunConfig.Clients` as an `AgentClientsConfig` | `AgentClientsConfigOverrides`, with `ChatClientConfigOverrides` and one type for each other family |
| `AgentRunConfig.LayerClients`, `MergeClients`, `LayerInstructions`, `LayerTools`, `SecurityAssigned` | The generated `Apply` and `Layer` of each type; `AgentRunConfig.Layer` composes them |

```csharp
// Before
var runConfig = new AgentRunConfig
{
    Voice = new VoiceRunConfig { ReadAloud = ReadAloudMode.Always },
    ToolOutputs = new ToolOutputRunPolicy { ShowResultShape = false },
    Clients = new AgentClientsConfig
    {
        Chat = new ChatClientConfig { ModelName = "gpt-5-mini", Temperature = 0.2 }
    }
};

// After
var runConfig = new AgentRunConfig
{
    Voice = new VoiceConfigOverrides { ReadAloud = ReadAloudMode.Always },
    ToolOutputs = new ToolOutputConfigOverrides { ShowResultShape = false },
    Clients = new AgentClientsConfigOverrides
    {
        Chat = new ChatClientConfigOverrides { ModelName = "gpt-5-mini", Temperature = 0.2 }
    }
};
```

An interface-typed member, such as a client's `ProviderOptions`, is given with `OverrideValue<T>.Of(...)`. To use a whole `ChatClientConfig` as a run layer, call `ChatClientConfigOverrides.FromDefinition(config)`.

## Absent, value, null and resets

Every member of an overrides type has four states: absent (inherit), a value, an explicit `null` where the setting is nullable, and a `Resets` pointer.

```json
{
  "toolOutputs": { "maxInlineResultBytes": null },
  "compaction": { "automatic": null },
  "clients": { "chat": { "temperature": 0.2 } },
  "resets": ["/collapsing", "/clients/decision"]
}
```

- `resets` are RFC 6901 pointers in camelCase. A reset returns a member to the agent definition's value and undoes what every lower layer gave. `AgentRunConfig`, `SubAgentRunConfig` and each workflow run entry take a top-level `resets`; every overrides section takes its own, relative to the section (`"resets": ["/temperature"]`).
- A reset restores the definition's value, for harness and middleware overrides too. Before, it restored the library default.
- A combine rule says how two layers meet: `Replace`, `Append`, `Narrow` or `Subset`. `SystemInstructions.Append`, `Tools.Additional` and `Security.PermissionOverrides` append; `ToolGraph.ExcludedTools` and `Security.Sandbox.Escape` narrow, so a later layer can add an excluded tool or deny an escape, and can never lift either.
- A run that sets a definition-only member is refused with its path (`override_not_overridable`): voice `Greeting`, `GreetingRedialWindow` and `ApprovalTimeout`; compaction `ForkCompaction`; collapsing `Enabled`, `CollapseClientTools`, `MaxFunctionNamesInDescription` and `NeverCollapse`; ToolGraph `AllowBackground`, `FullSchema` and `IncludeMathOperators`; a client's `Middleware`.
- Unknown members, mistyped values and duplicate members are refused with their path (`override_unknown_member`, `override_invalid_value`, `override_duplicate_member`). Members that exist only in a process (`Tools.Mode`, `Tools.Additional`, `Streaming.Callback`, a client's `ProviderConfig`, `ProviderOptions` and `Override`) are refused in a JSON run document (`override_member_not_readable`).

## Behavior changes

- Layers merge member by member. Before, a later layer replaced an earlier one for voice, compaction, collapsing, tools, context, streaming, goals, ToolGraph and tool outputs. A voice section a run sets (`Turn`, `BargeIn`, ...) changes only the members it names, and `ToolOutputs.RetrievalLimits` is a partial layer.
- An explicit `null` clears a nullable setting (`maxInlineResultBytes`, `showResultShape`) instead of leaving it.
- An empty `compaction` object means no override. Before, it switched automatic compaction off. Write `automatic: null` for that.
- A run's `Clients.Chat` changes the members it names. Before, it replaced the whole chat client. A run whose `Provider` differs from the agent's drops the agent's `Endpoint`, `CustomHeaders`, `ProviderConfig` and `ProviderOptions`.
- `AgentRunConfig.Security` is `null` when no layer chose security. Read the effective value with `EffectiveSecurity()`. A sandbox denial cannot be lifted by a later layer, and a workflow entry that sets only the approval policy keeps the definition's denial.
- `AgentRunConfig.UploadStrategy` is nullable: `null` means not set, and an explicit `Auto` in a later layer overrides an earlier `Hosted`.
- A subagent run configuration entry for one target now appends its system instructions, additional tools and feature run configs to the shared `All` entry's, and keeps runtime tools, the tool mode, harness configuration and the catalog pin. Before, it replaced them.
- `SubAgentRunDefaults` is generated from the members marked `[DescendantDefault]`. `AllowUserQuestions` is a nullable value and is no longer OR-ed across layers, so a more specific layer can turn it off.
- A client family can be set to `UseOwn` and back to `FallbackToParent` in a later layer (`AgentClientInheritance`, `{"chat":"useOwn"}`).
- Wire names: `failureMode` is its name (`FailClosed`, `PreserveInline`), `security.approval` and `sandbox.escape` are `ReviewProtectedActions`, `AutoApprove`, `Ask` and `Deny`, voice and transport values are camel case (`whenInputWasAudio`, `realtime`). Run documents report errors as `AgentRunConfigurationException`, not `JsonException`.

## AgentConfig is immutable

`AgentConfig` is a `sealed record` with `init` members, and every section it holds is an immutable record too (`CompactionConfig`, `CollapsingConfig`, `VoiceConfig`, the provider client configs, `RetryPolicySection`, ...). Collections are `ImmutableArray<T>`. Every builder in every package returns a new definition and leaves the one it was called on unchanged.

```csharp
// Before: the builders changed the config they were called on
var config = new AgentConfig { Name = "assistant" };
config.WithOpenAI("gpt-5-mini");
config.Clients.Decision = new DecisionClientConfig { ModelName = "decision-1" };
config.WithCompaction(c => c.Automatic = policy);

// After: assign the result
var assistant = new AgentConfig { Name = "assistant" }
    .WithOpenAI("gpt-5-mini")
    .WithClientConfig(ProviderClientFamily.Decision, new DecisionClientConfig { ModelName = "decision-1" })
    .WithCompaction(c => c with { Automatic = policy });
```

A call whose result is discarded changes nothing, so the analyzers `HPDCFG008` (an `AgentConfig` builder) and `HPDCFG009` (an `ImmutableArray` or `ImmutableList` method) report it as an error.

| Removed | Use instead |
| --- | --- |
| `AgentConfig.Clone()`, `AgentConfigCopies.Clone` | `with`: a record is its own copy |
| `SetClientConfig`, `SetChatClientConfig`, `UpdateChatClientConfig`, `UpdateClientConfig` | `WithClientConfig`, `WithChatClientConfig(ChatClientConfig?)`, `WithChatClientConfig(Func<ChatClientConfig, ChatClientConfig>)`, `WithClientConfig<TConfig>(family, update)` |
| `AgentPermissionsConfig.Set`, `Clear` | `With`, `Without`, which return a new `AgentPermissionsConfig` |
| Mutating callbacks on `WithRetry`, `WithErrorHandling`'s `configureRetry`, `WithGoals`, `WithPlanMode`, `WithCompaction`, `ConfigureHarnessCollapsing` | `Func<TSection, TSection>`: `retry => retry with { ... }` |
| `config.Functions.Add(...)` and other collection mutation | `config with { Functions = config.Functions.Add(...) }` |

`ProviderClientConfig` is an abstract record, so `new ProviderClientConfig()` no longer compiles; use a family record. The process-local parts of a definition (functions, capability sources, MCP policy, harness instances, client `Override`, `Middleware` and `ConfigureOptions`) are shared by reference between a definition and its copies. A definition's `ToString` prints only its name. `WithMcp` and `WithMcpOptions` copy the options instead of changing the shared ones.

The runtime never writes to a registered definition: stored-agent updates, YAML and JSON loading, and a child built from its parent's configuration all build new values.

## What to check

- Replace each removed type name above. The compiler finds them.
- Search for builder calls used as statements (`config.WithX(...);`) and assign the result. `HPDCFG008` finds them.
- A run that relied on `Clients.Chat` replacing the agent's chat client now inherits the members it leaves out. Name the members you want to change, or `Resets` the ones you want back.
- A run document that sets a definition-only member now fails with its path. Move the setting to the agent definition.
- A reset now restores what your definition gives, not the library default.
- Regenerate the TypeScript client. `AgentRunConfig` and its sections are typed from the overrides, and `resets` is typed on each.
