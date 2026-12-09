# Silero and Smart Turn providers

This pre-1.0 change rewrites the Silero voice activity provider over HPD-Audio's Silero model and adds a Smart Turn end-of-turn provider. It is breaking; there are no aliases.

`HPD-Agent.Providers.Audio.Silero` now creates `IVoiceActivityDetector` components, the contract voice calls use, from `HPD-Audio.VoiceActivity.Silero`. It no longer references `HPD-Agent.Audio` or ONNX Runtime directly. `HPD-Audio.VoiceActivity.Silero` ships the model and copies it to `hpd-models/` in the build output, so the model path is optional.

Before:

```csharp
agent.WithSileroVoiceActivity("/models/silero_vad.onnx");
```

After:

```csharp
agent.WithSileroVoiceActivity();                       // the shipped model
agent.WithSileroVoiceActivity("/models/silero_vad.onnx");
```

The new `HPD-Agent.Providers.Audio.SmartTurn` package (provider key `smart-turn`) creates `IEndOfTurnDetector` components from `HPD-Audio.TurnDetection.SmartTurn`, which ships its model the same way:

```csharp
var support = new AgentConfig { Name = "support" }
    .WithSileroVoiceActivity()
    .WithSmartTurnEndOfTurn(configure: o => o.IntraOpThreads = 2);
```

A call uses the agent's `Clients.VoiceActivity` and `Clients.EndOfTurn` when set. Without them it uses Silero and Smart Turn with their shipped models anyway, so neither provider is needed for the defaults. Each model is loaded once per process for each set of settings (`SileroVoiceActivityModel.Shared`, `SmartTurnDetector.Shared`); a load that fails is not kept, so a later call tries again. A Silero detector holds per-call state, so each call gets its own over the shared model; Smart Turn is shared.

A JSON-only agent can name `silero` or `smart-turn` only when the application references the provider package.

## Removed and changed

| Before | After |
| --- | --- |
| `WithSileroVoiceActivity(string modelPath, string? model = null, string? modelSha256 = null, Action<SileroVadOptions>? configure = null)`; an empty path threw | `WithSileroVoiceActivity(string? modelPath = null, ...)`; null uses the shipped model |
| `SileroAudioProvider` implemented `IVoiceActivitySourceProvider` and `IDisposable` | Implements `IProviderClientFactory<IVoiceActivityDetector>`; `SileroAudioProvider.CreateDetector(SileroVadOptions?)` and `SileroAudioProvider.SampleRate` are new |
| `HPD.Agent.Providers.Audio.Silero.SileroModelArtifact` | `HPD.Audio.VoiceActivity.Silero.SileroModelArtifact` |
| `SileroModelArtifact.OfficialSha256`, `OfficialLength` | `Sha256`, `Length` |
| `SileroModelArtifact.OnnxRuntimeVersion`, `NativeRuntimeAssets` | Removed |
| `SileroVadOptions.ModelSha256` defaulted to `OfficialSha256` | Defaults to `SileroModelArtifact.Sha256` (the same Silero VAD 6.2 digest) |
| — | `HPD-Agent.Providers.Audio.SmartTurn`: `WithSmartTurnEndOfTurn(modelPath?, model?, modelSha256?, configure?)`, `SmartTurnEndOfTurnOptions` (`ModelPath`, `ModelSha256`, `IntraOpThreads`), `SmartTurnAudioProvider` (`Key = "smart-turn"`, `GetDetector`) |
| — | `SileroVoiceActivityModel.Shared(options)` and `SmartTurnDetector.Shared(options)` in HPD-Audio |
