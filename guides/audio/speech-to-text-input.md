# Uploaded Audio

A user can send an audio file in a message: a voice note, an MP3 or a WAV. `VoiceConfig.Uploads` decides what the model gets. It is part of core `HPD-Agent`; no audio package is needed, only a speech-to-text provider for transcripts.

This page is about files in messages. Calls are in [Voice Calls](voice-calls.md). A run on a [realtime model](realtime-audio.md) always gives the file to the model as audio (MP3 and WAV are converted to PCM first); `Uploads` does not apply to it.

## Send Audio

```csharp
using HPD.Agent;
using Microsoft.Extensions.AI;

var audio = AudioContent.Mp3(await File.ReadAllBytesAsync("note.mp3"));
audio.Name = "note.mp3";

var chat = await runtime.CreateSessionAsync();
await chat.RunAsync(new UserMessagesInputEvent
{
    Messages = [new ChatMessage(ChatRole.User, [new TextContent("What does this say?"), audio])]
});
```

Any `DataContent` with an `audio/*` media type counts. Typed text in the same message is kept.

## Handling

A chat model is assumed not to hear audio, so by default the agent transcribes the file with its speech-to-text client and the model gets the transcript.

| `Uploads.Handling` | The model gets |
| --- | --- |
| `Transcribe` (default) | A transcript made with the agent's speech-to-text client, never the file. |
| `ReferenceOnly` | A note that an audio file was sent (name, type and size): no file and no transcript. |
| `Reject` | Nothing: the run is refused before the model is called. |
| `SendToModel` | The file, unchanged. No speech-to-text client is needed. |

```csharp
var assistant = new AgentConfig { Name = "assistant" }
    .WithOpenAI("gpt-5-mini")
    .WithOpenAISpeechToText("gpt-4o-mini-transcribe");   // Transcribe is the default
```

A run overrides the section with `AgentRunConfig.Voice` (`VoiceConfigOverrides.Uploads`); members it leaves out keep the agent's value.

## Models That Take Audio

Some chat models take audio input directly, for example `gpt-4o-audio-preview`, Gemini models and Voxtral. To give them the file instead of a transcript, use `SendToModel`:

```csharp
var listener = new AgentConfig { Name = "listener" }
    .WithOpenAI("gpt-4o-audio-preview")
    .WithVoice(voice => voice with
    {
        Uploads = new VoiceUploadsConfig { Handling = UploadedAudioHandling.SendToModel }
    });
```

```json
{
  "name": "listener",
  "voice": { "uploads": { "handling": "sendToModel" } }
}
```

The agent does not check whether the model takes audio; with `SendToModel` a model that does not will fail or ignore the file.

## Transcripts

A transcript replaces the file in the message as text, `[Audio transcript of note.mp3] ...`, so history stores the transcript, not the audio. The speech-to-text client is the run's (`Clients.SpeechToText`), resolved only when a transcript is needed. `ReadAloud = WhenInputWasAudio` still counts a transcribed file as audio input.

## Errors

The run is refused with an `AgentRunConfigurationException` (path `voice.uploads`) and the model is not called when:

| Code | Why |
| --- | --- |
| `uploaded_audio.rejected` | `Handling` is `Reject`. |
| `uploaded_audio.no_speech_to_text` | `Handling` is `Transcribe` and the agent has no speech-to-text client. Add one, or use `SendToModel` for a model that takes audio. |
| `uploaded_audio.not_transcribable` | `Handling` is `Transcribe` for a file sent by URI or hosted-file reference; only a file sent with its bytes can be transcribed. |

## Related Reading

- [Audio Overview](overview.md)
- [Content Upload And Resolution](../content/content-upload-and-resolution.md)
- [OpenAI Audio Provider](../providers/openai-audio.md)
