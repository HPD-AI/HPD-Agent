# Agent client access

This pre-1.0 change gives code outside a run one way to get an agent's provider clients, and makes `AgentClientSet` resolve every client the way runs do. It is breaking; there are no aliases.

`AcquireClientsAsync` returns an agent's clients for work outside a run, such as a call or a session that needs the agent's speech clients. It is on `AgentRuntime` and on the feature context (`AgentRuntimeFeatureContext`). It builds the agent on first use. Each client resolves the first time it is asked for, exactly as the agent's runs resolve it: the given run config's selection, then the agent's client objects, then its provider configuration and defaults, with the family's middleware, the agent's client cache and its credentials. The set is the lease: dispose it to release the clients.

```csharp
await using var clients = await runtime.AcquireClientsAsync("support");
var tts = await clients.GetTextToSpeechAsync(ct);
var chat = await clients.GetChatAsync(ct);
```

`AgentClientSet` no longer has a property per client. Read clients with the `Get…Async` methods, in runs and outside them.

Before:

```csharp
var tts = context.ClientSet?.TextToSpeech;
```

After:

```csharp
var tts = context.ClientSet is { } clients
    ? await clients.GetTextToSpeechAsync(cancellationToken)
    : null;
```

The properties were filled only for client objects (`Override`), so a provider named in the definition, such as `WithElevenLabsTextToSpeech`, was always null through them. The methods return it.

Code that built clients with `ProviderFamilyClientRuntime` uses `AcquireClientsAsync`. `ProviderFamilyClientRuntime` skipped the agent's overrides, family middleware, client cache and execution identity; the client set applies them.

Before:

```csharp
var factory = new ProviderFamilyClientRuntime(composition, providers, services);
var tts = await factory.CreateAsync<ITextToSpeechClient>(agentConfig, ProviderClientFamily.TextToSpeech);
```

After:

```csharp
await using var clients = await runtime.AcquireClientsAsync(agentId);
var tts = await clients.GetTextToSpeechAsync(ct);
```

Voice activity and end-of-turn components resolve from the agent's `Clients.VoiceActivity` and `Clients.EndOfTurn`. Their contracts belong to the provider packages, so the caller names them:

```csharp
var vad = await clients.GetVoiceActivityAsync<IVoiceActivityDetector>(ct);
var endOfTurn = await clients.GetEndOfTurnAsync<IEndOfTurnDetector>(ct);
```

A subagent that inherits a client its caller holds as a client object now gets it for every family. Before, only the chat client was lent; realtime, speech, image, embedding and hosted-file client objects were silently not passed on.

Disposing an agent releases client sets that `AcquireClientsAsync` handed out and that are still held, such as those of live calls.

## Removed and changed

| Before | After |
| --- | --- |
| `AgentClientSet.Chat`, `TextToSpeech`, `SpeechToText`, `Realtime`, `ImageGenerator`, `EmbeddingGenerator`, `HostedFiles` | `GetChatAsync`, `GetTextToSpeechAsync`, `GetSpeechToTextAsync`, `GetRealtimeAsync`, `GetImageGeneratorAsync`, `GetEmbeddingGeneratorAsync`, `GetHostedFilesAsync` |
| — | `AgentClientSet.GetChatAsync`; throws `ClientSetupException` when the agent has no chat client |
| `AgentClientSet.GetProviderComponentAsync<TComponent>(family, identity, ownFactory)` | `GetVoiceActivityAsync<TComponent>()` and `GetEndOfTurnAsync<TComponent>()`, resolved from the agent's configuration |
| `AgentClientSet.Empty`, `AgentClientSet.ForChat`, public constructor and `init` properties | Removed or internal. Sets come from a run or from `AcquireClientsAsync` |
| `AgentClientSet.ResolvedConfigs` and `ExecutionIdentities` could be set | Read-only |
| `ProviderFamilyClientRuntime` (public) | Internal. Use `AcquireClientsAsync` |
| — | `AgentRuntime.AcquireClientsAsync(agentId, run?, cancellationToken)` and `AgentRuntimeFeatureContext.AcquireClientsAsync` |
| A subagent did not get its caller's non-chat client objects | It gets them |
| `HPD-Agent.Audio` text-to-speech output ignored a named text-to-speech provider | It uses it |
