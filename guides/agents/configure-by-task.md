# Configuration By Task

Settings live in a few places, each with its own lifetime. This page starts from what you want to change and names where it is set.

## The Places

| Place | Set with | Lifetime |
| --- | --- | --- |
| Agent definition | `AgentConfig` and its `With*` extensions, `AddAgent(id, config)` | Every run of that agent |
| Runtime | `AgentRuntimeBuilder` methods | The whole runtime: every agent, channel and call |
| Runtime run defaults | `AgentRuntimeBuilder.WithRuntimeRunConfig(AgentRunConfig)` | Every run the runtime starts, unless a run sets its own |
| One run | `AgentRunConfig`, passed as `runConfig:` to `RunAsync` or as `RunConfig` on an input event; `AgentRunOptions` on `RunAsync(input, options)` | That run only |
| A channel | `ChannelOptions` on `runtime.Channels.GetOrOpenAsync`, `ChannelInput` on `SendAsync` | Every input sent through that channel (or one input) |
| Voice calls | `AddVoice(options => ...)` (`VoiceOptions`) and the route extensions | Every call the runtime answers |
| Bots | The bot's config (`SlackBotConfig` and the other `BotChannelConfig` types) | Every message from that platform |

As a rule, the agent definition says how an agent behaves, the run config changes that for one run, and the runtime, channel, voice and bot settings say who answers and where input comes from.

## Run Overrides

A run changes an agent's settings with an `Overrides` type, not a copy of the setting. Each setting is declared once, on the definition (`ToolOutputConfig`, `VoiceConfig`, `CompactionConfig`, `CollapsingConfig`, `ToolGraphConfig`, `ChatClientConfig` and the other client families, ...), and the members a run may change are marked `[RunOverridable]`. The matching `XxxOverrides` type is generated from that declaration, so a run and a definition cannot disagree about a setting's name, type or JSON shape.

| `AgentRunConfig` member | Overrides type | Definition it overrides |
| --- | --- | --- |
| `ToolOutputs` | `ToolOutputConfigOverrides` | `AgentConfig.ToolOutputs` |
| `Voice` | `VoiceConfigOverrides` | `AgentConfig.Voice` |
| `Compaction` | `CompactionConfigOverrides` | `AgentConfig.Compaction` |
| `Collapsing` | `CollapsingConfigOverrides` | `AgentConfig.Collapsing` |
| `ToolGraph` | `ToolGraphConfigOverrides` | `AgentConfig.ToolGraph` |
| `Clients` | `AgentClientsConfigOverrides`, with `ChatClientConfigOverrides` and one type for each other family | `AgentConfig.Clients` |
| `Security`, `SystemInstructions`, `Tools`, `Context`, `Streaming`, `Goals` | `AgentSecuritySettingsOverrides`, `SystemInstructionsSettingsOverrides`, `AgentToolsSettingsOverrides`, `AgentContextSettingsOverrides`, `StreamingSettingsOverrides`, `GoalRunSettingsOverrides` | Run-only: the library defaults |

Every member of an overrides type is in one of four states:

| You write | Meaning |
| --- | --- |
| Nothing (absent) | Inherit: the agent's value, or the value a lower layer gave |
| A value | Use it for this run. A nested section changes only the members it names, so `Voice.Turn.CompleteSilence` leaves the rest of `Turn` alone |
| `null` | Clear a nullable setting for this run (`MaxInlineResultBytes`, `ShowResultShape`, `Compaction.Automatic`). Any other member refuses `null` with `override_null_not_allowed` |
| A `Resets` pointer | Return the member to the agent definition's value, undoing every lower layer. Pointers are RFC 6901, in camelCase |

```csharp
var runConfig = new AgentRunConfig
{
    ToolOutputs = new ToolOutputConfigOverrides
    {
        ShowResultShape = false,      // a value
        MaxInlineResultBytes = null   // null: no inline limit for this run
    },
    Voice = new VoiceConfigOverrides
    {
        ReadAloud = ReadAloudMode.Always,
        Turn = new VoiceTurnConfigOverrides { CompleteSilence = TimeSpan.FromMilliseconds(600) }
    },
    Clients = new AgentClientsConfigOverrides
    {
        Chat = new ChatClientConfigOverrides { Temperature = 0.2 }
    },
    Compaction = new CompactionConfigOverrides { Automatic = null },
    Resets = ["/collapsing", "/clients/decision"]
};
```

The same override as a run document, and from the TypeScript client:

```json
{
  "toolOutputs": { "showResultShape": false, "maxInlineResultBytes": null },
  "voice": { "readAloud": "always", "turn": { "completeSilence": "00:00:00.6" } },
  "clients": { "chat": { "temperature": 0.2 } },
  "compaction": { "automatic": null },
  "resets": ["/collapsing", "/clients/decision"]
}
```

```typescript
await thread.send('Read me today\'s agenda', {
  runConfig: {
    toolOutputs: { showResultShape: false, maxInlineResultBytes: null },
    voice: { readAloud: 'always', turn: { completeSilence: '00:00:00.6' } },
    clients: { chat: { temperature: 0.2 } },
    compaction: { automatic: null },
    resets: ['/collapsing', '/clients/decision'],
  },
});
```

`AgentRunConfig`, `SubAgentRunConfig` and every workflow run entry take a top-level `resets`. A reset pointer cannot sit beside a value for the same member or one inside it in the same layer.

An empty `compaction` object means no override. To turn automatic compaction off for a run, write `automatic: null`.

### Layering

Layers combine member by member, a later layer over an earlier one. A member's `Combine` rule says how two values meet:

| Rule | Two layers give | Used by |
| --- | --- | --- |
| `Replace` | The later value wins; a nested record merges member by member | Most members |
| `Append` | The later items or text follow the earlier ones | `SystemInstructions.Append`, `Tools.Additional`, `Security.PermissionOverrides` |
| `Narrow` | The later layer gives the whole list and keeps every earlier item | `ToolGraph.ExcludedTools`, `Security.Sandbox.Escape` (a run can deny an escape, and can never turn a denial back into a question) |
| `Subset` | The later layer gives the whole list and every item is in the earlier one | A setting declared with it (no built-in agent setting uses it yet) |

A layer that breaks a `Narrow` or `Subset` rule is refused, and the error names the item and the two layers. A reset cannot loosen one either.

### Definition-only members

A run cannot change what only the definition can decide. A run that sets one is refused with `override_not_overridable` and the member's path:

| Section | Definition only |
| --- | --- |
| `Voice` | `Greeting`, `GreetingRedialWindow`, `ApprovalTimeout` (they act when no run is going) |
| `Compaction` | `ForkCompaction` |
| `Collapsing` | `Enabled`, `CollapseClientTools`, `MaxFunctionNamesInDescription`, `NeverCollapse` |
| `ToolGraph` | `AllowBackground`, `FullSchema`, `IncludeMathOperators` |
| `Clients.<family>` | `Middleware` |

Members that exist only in a process are set in C# and are not readable from a JSON run document (`override_member_not_readable`): `Tools.Mode`, `Tools.Additional`, `Tools.ClientAppProviders`, `Context.SharedProperties`, `Streaming.Callback`, and a client's `ProviderConfig`, `ProviderOptions` and `Override`. Unknown members and mistyped values are refused with their path (`override_unknown_member`, `override_invalid_value`).

## Model And Provider

| I want to | Where |
| --- | --- |
| Pick the chat provider and model | `AgentConfig.Clients.Chat` (`Provider`, `ModelName`), or `WithProvider(providerKey, modelName)`. See [Providers Overview](../providers/overview.md). |
| Use another model for one run | `AgentRunConfig.Clients.Chat` |
| Set temperature, max tokens or reasoning for one run | The chat run settings under `AgentRunConfig.Clients.Chat` (`Temperature`, `MaxOutputTokens`, `Reasoning`, ...) |
| Change the speech-to-text or text-to-speech provider, or the voice | `AgentConfig.Clients.SpeechToText` and `AgentConfig.Clients.TextToSpeech` (`VoiceId`, `Language`, `Speed`, ...) |
| Change voice activity or end-of-turn detection | `AgentConfig.Clients.VoiceActivity` and `AgentConfig.Clients.EndOfTurn` |
| Resolve API keys | `AgentRuntimeBuilder.WithSecretResolver`. See [Provider Keys And Env Vars](../../reference/provider-keys-and-env-vars.md). |

## Instructions, Tools And Limits

| I want to | Where |
| --- | --- |
| Change the system prompt | `AgentConfig.SystemInstructions` or `WithInstructions`; for one run, `AgentRunConfig.SystemInstructions` |
| Add tools | `AgentConfig.WithToolHarness<T>()`; per run, `AgentRunConfig.Harnesses`. See [Configure A Harness Per Run](../tools/configure-a-harness-per-run.md). |
| Limit the model's tool-calling iterations | `AgentConfig.MaxAgenticIterations` |
| Limit subagent nesting | `AgentConfig.MaxSubAgentDepth` |
| Compact long histories | `AgentConfig.WithCompaction`; per run, `AgentRunConfig.Compaction`. See [Compaction](../sessions-and-streaming/compaction.md). |
| Change retries and error handling | `AgentConfig.Resilience` and `AgentConfig.ErrorHandling` |

## Permissions

| I want to | Where |
| --- | --- |
| Mark a tool as needing approval | `[RequiresPermission]` on the function. See [Permissions Middleware](../middleware/permissions.md). |
| Change what one run may do without asking | `AgentRunConfig.Security` (`Approval`, `PermissionOverrides`, `Escape`) |
| Let a caller approve by speech or keypad | `VoiceConfig.Approvals` and `ApprovalTimeout` on the agent |

## Middleware And Hooks

| I want to | Where |
| --- | --- |
| Run middleware for every agent | `AgentRuntimeBuilder.WithMiddleware` (shared middleware) |
| Run middleware with settings for one agent | `AgentConfig.WithMiddleware<T>(config)` |
| Run middleware for one run | `AgentRunConfig.RuntimeMiddleware` (C# only) |
| Greet a new conversation | `OnChannelOpenedAsync` in shared middleware |
| Do something when a call starts or ends | `IVoiceCallMiddleware` in shared middleware |

[Hook Levels](../middleware/hook-levels.md) shows where each hook fires.

## Busy Threads

What new input does while its thread is still answering (`Join`, `Queue`, `Interrupt` or `Reject`):

| Set on | Applies to | Default |
| --- | --- | --- |
| `AgentConfig.WhenBusy` | Every input to that agent that sets nothing else | `Join` |
| `AgentRunOptions.WhenBusy` | One `RunAsync` call | the agent's |
| `ChannelOptions.WhenBusy`, `ChannelInput.WhenBusy` | Input sent through a channel; the input's value wins | the agent's |
| `VoiceOptions.WhenBusy` | Caller speech on calls | `Interrupt` |
| `BotChannelConfig.WhenBusy` | Bot messages | the agent's |

## Who Answers And Where

| I want to | Where |
| --- | --- |
| Pick the agent that answers a channel | `ChannelOptions.Binding`, or `Route` to choose per input. See [Choose Who Answers](../channels/overview.md#choose-who-answers). |
| Pick the agent that answers callers | `VoiceOptions.Binding` or `VoiceOptions.Route` in `AddVoice` |
| Pick the agent that answers a bot | `Binding` or `Route` on the bot's config |
| Start a conversation in an existing session | `Session` on `ChannelOptions`, `VoiceOptions` or the bot's config |
| Forget a conversation when it closes | `Persist = false` on `ChannelOptions` or `VoiceOptions` |
| Move existing conversations to another agent | `Binding` and `Route` apply on every send, so changing them is enough; `Session` applies only on first open. See [Change Who Answers Existing Conversations](../channels/overview.md#change-who-answers-existing-conversations). |
| Keep channels across restarts | `AgentRuntimeBuilder.WithChannelStore` |
| Store sessions | `WithSessionStore`, `WithFileSessionStore` or `WithInMemorySessionStore` |

## Voice Calls

| I want to | Where |
| --- | --- |
| Change how the agent behaves on calls: greeting, barge-in, end of turn, output, recording | `AgentConfig.Voice`, with `WithVoice`. See [Voice Calls](../audio/voice-calls.md#configure-the-agent). |
| Change those for one run | `AgentRunConfig.Voice` (`VoiceConfigOverrides`): the members it sets replace the agent's, the rest are kept. See [Run Overrides](#run-overrides). |
| Read replies aloud outside calls | `VoiceConfig.ReadAloud` |
| Handle audio files sent in messages | `VoiceConfig.Uploads`. See [Uploaded Audio](../audio/speech-to-text-input.md). |
| Take browser, SIP, Twilio or LiveKit calls | `AddWebRtcCalls`, `AddSipCalls`, `AddTwilioCalls`, `AddLiveKitCalls`, or `AddVoiceCalls` in ASP.NET |
| Set up a SIP trunk, Twilio webhooks, LiveKit rooms or firewall ports | The RealtimeMedia options passed to the route extensions. See the RealtimeMedia docs. <!-- TODO: link RealtimeMedia docs: guides/call-options.md, guides/firewalls-and-ports.md; SIP, Twilio and LiveKit have no page there yet --> |
| Wait longer for call-start hooks | `VoiceOptions.CallStartedTimeout` |

## Runtime

| I want to | Where |
| --- | --- |
| Log or trace runs | `WithLogging`, `WithTelemetry`, `WithTracing`. See [Logging And Telemetry](../observability/logging-and-telemetry.md). |
| Wait longer (or not at all) for `OnChannelOpenedAsync` | `WithChannelOpenedTimeout` |
| Set run settings every run starts with | `WithRuntimeRunConfig` |
| Use services from dependency injection | `WithServiceProvider` |
