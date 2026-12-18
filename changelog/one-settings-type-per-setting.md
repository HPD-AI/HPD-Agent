# One settings type per setting

This pre-1.0 change is breaking; there are no aliases, shims or compatibility overloads.

Before, a setting that a run could change was written twice: once on the agent definition (`VoiceConfig`, `ToolOutputConfig`, ...) and again as a hand-written run copy (`VoiceRunConfig`, `ToolOutputRunPolicy`, ...), with a hand-written merge between them. The copies drifted: a member was missing, a merge forgot one, `Auto` meant "not set".

After, each setting is one `sealed partial record` marked `[AgentConfig]`. The members a run may change carry `[RunConfig(Combine...)]`. The same type is used by the agent definition, the run, harnesses and middleware, and the framework generates the property bodies and a member table from that declaration. Layering, resets, the strict JSON reader, the JSON schema and the TypeScript client are built from the table.

See [Run Settings](../guides/agents/configure-by-task.md#run-settings) and [Add A Setting](../guides/agents/add-a-setting.md).

## Types

| Removed | Use instead |
| --- | --- |
| `ToolOutputConfig`, `ToolOutputRunPolicy` | `ToolOutputSettings` |
| `VoiceConfig`, `VoiceRunConfig` | `VoiceSettings`, with `VoiceTurnSettings`, `VoiceBargeInSettings`, `VoicePreemptiveSettings`, `VoiceOutputSettings`, `VoiceRecordingSettings`, `VoiceUploadsSettings` |
| `CompactionConfig`, `CompactionRunPolicy` | `CompactionSettings` |
| `CollapsingConfig`, `CollapsingRunPolicy` | `CollapsingSettings` |
| `ToolGraphConfig`, `ToolGraphRunPolicy` | `ToolGraphSettings` |
| `AgentSecurityRunConfig`, `AgentSandboxRunConfig`, `AgentPermissionsConfig` | `AgentSecuritySettings`, `AgentSandboxSettings`; permission overrides are `AgentSecuritySettings.PermissionOverrides` |
| `SystemInstructionsRunConfig`, `AgentToolsRunConfig`, `ToolSelectionConfig`, `AgentContextRunConfig`, `StreamingRunConfig` | `SystemInstructionsSettings`, `AgentToolsSettings`, `AgentContextSettings`, `StreamingSettings` |
| `GoalRunConfig`, `GoalPolicyOverrideConfig` | `GoalSettings`, `GoalPolicySettings` |
| `AgentClientsConfig` | `ClientsSettings` |
| `ChatClientConfig` and one record for each other family (`RealtimeClientConfig`, `DecisionClientConfig`, ...) | `ChatClientSettings`, `RealtimeClientSettings`, `DecisionClientSettings`, and so on |
| The abstract `ProviderClientConfig` | The interface `IProviderClientSettings` |
| `[RunOverridable]`, `OverrideValue<T>`, `IConfigOverrides`, `IConfigOverridesReader` | `[RunConfig(Combine...)]`; a run sets members of the record itself |
| `SearchSettingsOverrides` and every other `XxxOverrides` of a harness or middleware config | The config record (`SearchSettings`) |
| `Combine.Append` | `Replace`, `Narrow` or `Subset`, by the member's meaning |
| `[SettingsLocal]` | `[ProcessLocal]` |
| `ConfigSchema`, `ConfigKind`, `GeneratedConfigContract`; the `readRun`, `layerRun` and `applyRun` delegates of `ConfigContract<T>` | `ConfigContract<T>` takes an optional `validate` action; it reads, layers and applies on `T` itself |

```csharp
// Before
var runConfig = new AgentRunConfig
{
    Voice = new VoiceRunConfig { ReadAloud = ReadAloudMode.Always },
    ToolOutputs = new ToolOutputRunPolicy { ShowResultShape = false },
    SystemInstructions = new SystemInstructionsRunConfig { Append = "Be brief." },
    Streaming = new StreamingRunConfig { CoalesceDeltas = true },
    Clients = new AgentClientsConfig
    {
        Chat = new ChatClientConfig { ModelName = "gpt-5-mini", Temperature = 0.2 }
    }
};
runConfig.Harnesses.For<SearchHarness>().Override(new SearchSettingsOverrides { MaxResults = 5 });

// After
var runConfig = new AgentRunConfig
{
    Voice = new VoiceSettings { ReadAloud = ReadAloudMode.Always },
    ToolOutputs = new ToolOutputSettings { ShowResultShape = false },
    SystemInstructions = new SystemInstructionsSettings { Append = "Be brief." },
    Streaming = new StreamingSettings { CoalesceDeltas = true },
    Clients = new ClientsSettings
    {
        Chat = new ChatClientSettings { ModelName = "gpt-5-mini", Temperature = 0.2 }
    },
    Resets = ["/toolOutputs/maxInlineResultBytes"]
};
runConfig.Harnesses.For<SearchHarness>().Override(new SearchSettings { MaxResults = 5 });
```

## Wire changes

| Before | After |
| --- | --- |
| `"systemInstructions": "text"`, with `override` and `append` on a run | `"systemInstructions": { "text": "...", "append": "..." }` |
| `toolSelection` | `tools` |
| `permissions.overrides` | `security.permissionOverrides` |
| `coalesceDeltas` | `streaming.coalesceDeltas` |
| Numbers for `failureMode`, `recoveryHistoryMode`, `approval`, `sandbox.escape`, and some voice and transport values | camelCase strings; a number is refused |

Only the members you set are written to a run document, and an explicit `null` is written. A member left out inherits.

## Resets, errors and combine rules

- `resets` is a list of absolute RFC 6901 pointers (`/toolOutputs/showResultShape`, `/voice/turn/completeSilence`, `/clients/chat`). `AgentRunConfig`, sub-agent defaults and each workflow run entry take one; a harness or middleware run entry has its own, relative to its config. A pointer may name a member at any depth or a whole group, but not a whole top-level section. A reset returns a member to the agent definition's value, and it cannot undo a lower layer's narrowing.
- A run document that names an unknown or repeated member, gives the wrong type or an enum number, sets a definition-only member, or names a process-local member is refused with `AgentRunConfigurationException`, a code and the full path (`override_unknown_member`, `override_duplicate_member`, `override_invalid_type`, `override_invalid_value`, `override_null_not_allowed`, `override_not_overridable`, `override_reset_unknown`, `override_reset_invalid`, `override_reset_conflict`, `override_narrow_violation`, `override_subset_violation`). Before, some sections threw `JsonException`.
- `Replace` takes the later value; `Narrow` keeps every lower item and may only add; `Subset` requires every item to be in the lower list. `Narrow` members are `Security.PermissionOverrides`, `Security.Sandbox.Escape`, `Goals.ToolAccess` and `ToolGraph.ExcludedTools`. A run restates the lower list to add to it.
- Layers are no longer joined with newlines: a later `SystemInstructions.Append` replaces the earlier one.

## Behavior changes

- Layers merge member by member, through nested groups. Before, a later layer replaced a whole section for voice, compaction, collapsing, tools, context, streaming, goals, ToolGraph and tool outputs.
- An empty `compaction` object means no change. Before, it switched automatic compaction off. Write `"automatic": null` for that.
- An unset provider family is an empty record, not `null`. A run whose `Clients.Chat` names a provider starts that family fresh; one that names none changes only the members it sets, and credentials inherited from a parent forbid changing the endpoint or provider config in a run.
- A parent's security is layered beneath its child's, so a child cannot loosen what its parent narrowed. A run cannot switch off a permission check a lower layer requires.
- Sub-agent descendant defaults carry every run section except `clients`, plus `resets`, harness and middleware entries.
- A reset of a harness or middleware setting restores the agent definition's value. Before, it restored the library default.

## Harnesses and middleware

A component's config is an `[AgentConfig]` record. A record with no `[RunConfig]` member is taken plainly in the constructor. A record with any is taken as `IConfig<T>` and read with `config.For(context)`; taking it plainly is the compile error `HPDCFG020`. A derived harness shares its base's settings record, since a settings record is sealed.

The coding harness config types (`CodingHarnessConfig`, `EditFileConfig`, `EditRecoveryConfig`, `EnvironmentContextConfig`, ...) are `[AgentConfig]` records. `EnvironmentContextConfig.ShellCommandArgumentsPrefixOverride` is an `ImmutableArray<string>`, and `WorkspaceConfiguration` and `DesanitizationMap` are `ImmutableDictionary` values.

## AgentConfig stays mutable

`AgentConfig` is still a class: builders change it and return it, and `AddAgent` copies it, so later edits to your object do not reach the registered agent. The settings it holds are immutable records, changed with `with`. `AgentConfig.ToPortable()` now also refuses a set process-local member of a settings record.

```csharp
var assistant = new AgentConfig { Name = "assistant" }.WithOpenAI("gpt-5-mini");
assistant.ToolGraph = new ToolGraphSettings { MaxSteps = 64 };
assistant.WithVoice(v => v with { Greeting = "Hi, this is Acme support." });
```

## What to check

- Replace each removed type name above. The compiler finds them.
- Regenerate the TypeScript client. `AgentRunConfig` and its sections are typed from the settings records, and `resets` is typed.
- Move `systemInstructions` strings to `{ "text": ... }`, rename `toolSelection`, `permissions.overrides` and `coalesceDeltas`, and write enums as camelCase strings.
- A run document that sets a definition-only member now fails with its path. Move the setting to the agent definition.
- A run that relied on `Clients.Chat` replacing the agent's chat client now inherits the members it leaves out when it names no provider. Name the members you want to change, or add a reset.
- Write resets as absolute pointers.
