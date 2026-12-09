# HPD-Agent.Audio removed; HPD-Agent.Voice is the audio package

This pre-1.0 change deletes `HPD-Agent.Audio` and everything that only it used. `HPD-Agent.Voice` and `HPD-Agent.Voice.AspNetCore` are the audio packages, under those names. It is breaking; there are no aliases, no mapping of old configuration and no decoder for removed events.

See [Audio Overview](../guides/audio/overview.md).

## What is gone

| Removed | Use instead |
| --- | --- |
| `HPD-Agent.Audio`, `HPD-Agent.Audio.LiveKit` (and its native assets and generator) | `HPD-Agent.Voice`: calls with `AddVoice`, `AddWebRtcCalls`, `AddSipCalls`, or `AddVoiceCalls` in ASP.NET. See [Voice Calls](../guides/audio/voice-calls.md). |
| `AgentConfig.Audio` (`AudioConfig`, the `audio` section), `AgentRunConfig.Audio` (`AudioRunConfig`) | `AgentConfig.Voice` (`VoiceConfig`, the `voice` section) and `AgentRunConfig.Voice`. |
| `WithAudio(...)`, `WithAudioRuntimeAttachment(...)` | `WithVoice(...)`. |
| `AudioInputMode`, `AudioOutputMode`, the audio policies (`InputMediaPolicy` and the rest) | `VoiceConfig.Uploads` for audio files in messages; `VoiceConfig.ReadAloud` for spoken replies. |
| `AudioSessionInputEvent` (`AUDIO_SESSION_INPUT`), `AgentInputResult.AudioSession`, `AgentInputRoutingClass.SessionControl` | Calls are channels; see [Runtime Channels](runtime-channels.md). `ActiveControl` is now `1`. |
| The 17 `AssistantAudio*` output and playback events | The `SpeechOutput*` events. |
| `PushTextToSpeechStreamRequest.PacingOptions` | None; no provider read it. `PushTextInputAggregationMode` is now in `HPD.Agent.Voice.Providers`. |

A stored definition with an `audio` section is refused, as any unknown field is. A stored journal that holds `AssistantAudio*` events is not decoded. The core `UserAudioTranscriptDelta`, `UserAudioTranscriptCompleted` and `UserAudioTranscriptFailed` events are unchanged.

## Uploaded audio files

What a run does with an audio file in a user message moves into core as `VoiceConfig.Uploads`. No audio package is needed.

```csharp
var assistant = new AgentConfig { Name = "assistant" }
    .WithOpenAI("gpt-5-mini")
    .WithOpenAISpeechToText("gpt-4o-mini-transcribe")
    .WithVoice(voice => voice with
    {
        Uploads = new VoiceUploadsConfig { Handling = UploadedAudioHandling.RouteByModel }
    });
```

| `Handling` | The model gets |
| --- | --- |
| `RouteByModel` (default) | The file when the chat model takes audio, else a transcript from the agent's speech-to-text client. |
| `TranscribeOnly` | A transcript. |
| `ReferenceOnly` | A note that a file was sent. |
| `Reject` | Nothing; the run is refused. |

Whether the model takes audio is `ModelTakesAudio` when set, else the model catalog's `audio` input modality. `AllowTranscription = false` forbids transcripts. A transcript that is needed with no speech-to-text client refuses the run with `uploaded_audio.no_speech_to_text`. Realtime runs still get the file as audio. See [Uploaded Audio](../guides/audio/speech-to-text-input.md).

The old policy's `RetainInputMediaArtifact`, `AllowDerivedTextPersistence` and `AllowDigestCapture` have no replacement: a transcribed file is stored as its transcript, and a file the model gets is stored like any other attachment.
