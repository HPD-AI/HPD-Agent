# Audio Overview

`HPD-Agent.Voice` is the audio package. With an audio provider package it gives an agent four kinds of audio:

| You want | Use | Guide |
| --- | --- | --- |
| Phone and browser calls answered by your agents | `AddVoice` on the runtime builder, with call routes | [Voice Calls](voice-calls.md) |
| Replies spoken outside calls, such as a read-aloud button or a reply to a voice note | `VoiceSettings.ReadAloud` | [Read-Aloud](text-to-speech-output.md) |
| An audio file a user sends in a message: given to the model, or transcribed first | `VoiceSettings.Uploads` (core, no package needed) | [Uploaded Audio](speech-to-text-input.md) |
| A realtime model that hears and speaks itself | `Clients.Realtime` and the realtime transport | [Realtime Audio](realtime-audio.md) |

```bash
dotnet add package HPD-Agent.Voice
dotnet add package HPD-Agent.Providers.Audio.OpenAI
dotnet add package HPD-Agent.Providers.Audio.ElevenLabs
```

## Where Settings Live

| What | Where |
| --- | --- |
| How the agent behaves by voice: greeting, approvals, read-aloud, barge-in, end of turn, output, recording, uploaded audio | `AgentConfig.Voice` (`VoiceSettings`), set with `WithVoice`; JSON section `voice` |
| Which speech-to-text, text-to-speech, realtime, voice-activity and end-of-turn providers it uses, and which voice it speaks in | `AgentConfig.Clients` |
| Who answers callers, in which session | `AddVoice(options => ...)` on the runtime builder |

`VoiceSettings` is plain data in core `HPD-Agent`, so a definition with a `voice` section loads without the voice package. A run overrides it with `AgentRunConfig.Voice`.

## Provider Families

Audio providers are resolved by client family, not by the chat provider.

| Family | Config slot | Used for |
| --- | --- | --- |
| Speech to text | `Clients.SpeechToText` | Callers' speech on calls, and transcripts of uploaded audio files. |
| Text to speech | `Clients.TextToSpeech` | Replies spoken on calls and read aloud. |
| Realtime | `Clients.Realtime` | Realtime model turns. |
| Voice activity | `Clients.VoiceActivity` | When a caller speaks (Silero). |
| End of turn | `Clients.EndOfTurn` | When a caller's turn is over (Smart Turn). |

| Provider key | Families |
| --- | --- |
| `openai` | speech to text, text to speech, realtime |
| `elevenlabs` | speech to text, text to speech |
| `silero` | voice activity |
| `smart-turn` | end of turn |

## What Gets Stored

- Messages keep text. A call's caller turns are stored as their transcripts, and the agent's replies as their text (what the caller heard when a reply was cut).
- A transcribed uploaded file is stored as its transcript, not as audio.
- Spoken replies are kept as artifacts in the session's content store only when asked: read-aloud replies always, call replies and call audio with `Recording`.

## Events

The caller's realtime transcripts are the core `UserAudioTranscriptDelta`, `UserAudioTranscriptCompleted` and `UserAudioTranscriptFailed` events. Call and speech-output events are listed in [Voice Calls](voice-calls.md#events).

## Where To Go Next

- [Voice Calls](voice-calls.md)
- [Read-Aloud](text-to-speech-output.md)
- [Uploaded Audio](speech-to-text-input.md)
- [Realtime Audio](realtime-audio.md)
- [OpenAI Audio Provider](../providers/openai-audio.md)
- [ElevenLabs Audio Provider](../providers/elevenlabs-audio.md)
