# Streaming transcript commits

This pre-1.0 change settles how streaming speech-to-text cuts a caller's speech into final transcripts, for every provider. It changes the provider contracts and the OpenAI and ElevenLabs providers. The contract changes are breaking; there are no aliases.

On a call, the caller's speech is committed at each end of speech the call's voice activity detection finds (`VoiceConfig.Turn.Commits = Local`, the default). Each commit has an id, and the final transcript names the commit it answers. The turn waits for its own commit's final, up to `Turn.TranscriptWait`, then sends the interim text it has; a final that arrives for a turn already sent is dropped, not sent as a new turn. A commit whose final has not arrived after `Turn.CommitTimeout` (5 s) is let go.

With `Turn.Commits = Provider`, the speech-to-text provider's own turn detection commits instead, tuned in that provider's options. A provider or model that has none fails the call's transcription.

```json
{
  "voice": { "turn": { "commits": "provider", "commitTimeout": "00:00:05" } },
  "clients": {
    "speechToText": {
      "provider": { "key": "openai" },
      "modelName": "gpt-transcribe",
      "providerOptions": { "serverVadSilenceDurationMilliseconds": 500 }
    }
  }
}
```

## Provider contracts

The streaming speech-to-text contracts (`IStreamingSpeechToTextParticipant` and the `StreamingSpeechToText*` types) were internal to `HPD-Agent.Audio`. They are now public in `HPD-Agent.Voice`, namespace `HPD.Agent.Voice.Providers`, so a provider package can implement them.

The push text-to-speech contracts, `TextToSpeechCapabilityProfile`, and the ids `AudioSessionId`, `OutputFlowId` and `ResponseId` move from `HPD-Agent.Audio` to the same namespace. A provider that implements them references `HPD-Agent.Voice`.

Before:

```csharp
using HPD.Agent.Audio;
using HPD.Agent.Audio.Output;

sealed class MyTts : IPushTextToSpeechStreamFactory { /* ... */ }
```

After:

```csharp
using HPD.Agent.Voice.Providers;

sealed class MyTts : IPushTextToSpeechStreamFactory { /* ... */ }
```

A streaming speech-to-text participant:

- Sets `StreamingSpeechToTextObservation.CommitOperationId` on the final transcript of each commit (on both copies when the provider sends a plain and a timestamped one), and on an error that ends the commit. It is null for audio the provider committed on its own.
- Answers a commit with nothing written since the previous one with `StreamingSpeechToTextCommitDispatchOutcome.Empty` and sends nothing. An empty commit is not an error.
- Accepts several commits in flight.
- Reports silence it added before a commit in `StreamingSpeechToTextCommitDispatch.PaddingSamples`.

`StreamingSpeechToTextCommitStrategy` means the same for every provider: `Manual` (the default) is committed only by the caller, `ProviderVoiceActivityDetection` only by the provider. A provider or model without its own turn detection refuses `ProviderVoiceActivityDetection` with `NotSupportedException`.

## OpenAI

- Provider turn detection (`server_vad`) is available on `gpt-transcribe`. `gpt-live-transcribe` stays manual and refuses it.
- New `OpenAISttOptions` settings for it: `ServerVadThreshold` (0 to 1, default 0.5), `ServerVadPrefixPaddingMilliseconds` (default 600) and `ServerVadSilenceDurationMilliseconds` (default 350). Out-of-range values fail provider validation.
- An empty commit (`input_audio_buffer_commit_empty`) no longer fails the session.
- Several commits can be in flight, matched to their transcripts by event id. A commit that times out frees its place.

```csharp
agent.WithOpenAISpeechToText("gpt-transcribe", configure: o => o.ServerVadSilenceDurationMilliseconds = 500);
```

## ElevenLabs

- `ElevenLabsSttOptions.VadThreshold` must be from 0 to 1, and `VadSilenceThresholdSeconds`, `MinSpeechDurationMilliseconds` and `MinSilenceDurationMilliseconds` must be positive. Before, any value was sent to ElevenLabs; now an out-of-range value fails provider validation with `provider.configuration_invalid`. They apply when the provider commits.
- A commit with less than 0.3 s of audio is padded with silence to 0.3 s. A commit with no audio is skipped.
- On a call, ElevenLabs' own VAD (1.5 s of silence by default) commits only with `Turn.Commits = Provider`; otherwise the call commits.

## Removed and changed

| Before | After |
| --- | --- |
| `HPD.Agent.Audio.Output.IPushTextToSpeechStreamFactory`, `IPushTextToSpeechStream`, `PushTextToSpeechStreamRequest`, `PushTextToSpeechInput`, `PushTextToSpeechAudioUpdate`, `TextToSpeechCapabilityProfile` | The same types in `HPD.Agent.Voice.Providers` (`HPD-Agent.Voice`) |
| `HPD.Agent.Audio.AudioSessionId`, `OutputFlowId`, `ResponseId` | `HPD.Agent.Voice.Providers.AudioSessionId`, `OutputFlowId`, `ResponseId` |
| Streaming speech-to-text contracts internal to `HPD-Agent.Audio` | Public in `HPD.Agent.Voice.Providers` |
| A final transcript did not say which commit it answered | `StreamingSpeechToTextObservation.CommitOperationId` |
| `StreamingSpeechToTextCommitDispatchOutcome` had only `DispatchedOutcomeUnknown` | Also `Empty` |
| — | `StreamingSpeechToTextCommitDispatch.PaddingSamples` |
| — | `VoiceTurnConfig.Commits` (`VoiceTranscriptCommits.Local` or `Provider`, JSON `"local"` / `"provider"`) and `VoiceTurnConfig.CommitTimeout` |
| OpenAI forced manual commit on every model | `gpt-transcribe` accepts provider turn detection |
| OpenAI `input_audio_buffer_commit_empty` failed the session | It answers the commit as empty |
| ElevenLabs VAD settings were not checked | Checked by provider validation |
