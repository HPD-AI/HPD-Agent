# Uploaded Audio

A user can send an audio file in a message: a voice note, an MP3 or a WAV. `VoiceConfig.Uploads` decides what the model gets. It is part of core `HPD-Agent`; no audio package is needed, only a speech-to-text provider when files are transcribed.

This page is about files in messages. Calls are in [Voice Calls](voice-calls.md). A run on a [realtime model](realtime-audio.md) always gives the file to the model as audio (MP3 and WAV are converted to PCM first), whatever `Uploads` says.

## Send Audio

```csharp
using HPD.Agent;
using Microsoft.Extensions.AI;

var audio = AudioContent.Mp3(await File.ReadAllBytesAsync("note.mp3"));
audio.Name = "note.mp3";

await runtime.RunAsync(new UserMessagesInputEvent
{
    Messages = [new ChatMessage(ChatRole.User, [new TextContent("What does this say?"), audio])],
    SessionId = "session-1",
    ThreadId = "main"
});
```

Any `DataContent` with an `audio/*` media type counts. Typed text in the same message is kept.

## Handling

| `Uploads.Handling` | The model gets |
| --- | --- |
| `RouteByModel` (default) | The file when the chat model takes audio; otherwise a transcript made with the agent's speech-to-text client. |
| `TranscribeOnly` | Always a transcript, never the file. |
| `ReferenceOnly` | A note that an audio file was sent (name, type and size): no file and no transcript. |
| `Reject` | Nothing: the run is refused before the model is called. |

Whether the chat model takes audio comes from `Uploads.ModelTakesAudio` when it is set. Otherwise it comes from the runtime's model catalog (`WithProviderModelCatalog`): a model listed with an `audio` input modality takes the file, and one listed without it gets the transcript. A model the catalog does not list gets the transcript when the agent has a speech-to-text client, and the file when it has none.

`Uploads.AllowTranscription` (default `true`) set to `false` forbids transcripts: `TranscribeOnly`, and `RouteByModel` with a model that does not take audio, then refuse the file.

```csharp
var assistant = new AgentConfig { Name = "assistant" }
    .WithOpenAI("gpt-5-mini")
    .WithOpenAISpeechToText("gpt-4o-mini-transcribe")
    .WithVoice(voice => voice with
    {
        Uploads = new VoiceUploadsConfig { Handling = UploadedAudioHandling.TranscribeOnly }
    });
```

```json
{
  "name": "assistant",
  "voice": { "uploads": { "handling": "transcribeOnly" } }
}
```

A run overrides the section with `AgentRunConfig.Voice` (`VoiceRunConfig.Uploads`).

## Transcripts

A transcript replaces the file in the message as text, `[Audio transcript of note.mp3] ...`, so history stores the transcript, not the audio. The speech-to-text client is the run's (`Clients.SpeechToText`), resolved only when a transcript is needed. `ReadAloud = WhenInputWasAudio` still counts a transcribed file as audio input.

## Errors

The run is refused with an `AgentRunConfigurationException` (path `voice.uploads`) and the model is not called when:

| Code | Why |
| --- | --- |
| `uploaded_audio.rejected` | `Handling` is `Reject`. |
| `uploaded_audio.no_speech_to_text` | A transcript is needed and the agent has no speech-to-text client. |
| `uploaded_audio.transcription_not_allowed` | A transcript is needed and `AllowTranscription` is `false`. |
| `uploaded_audio.not_transcribable` | A transcript is needed for a file sent by URI or hosted-file reference; only a file sent with its bytes can be transcribed. |

## Related Reading

- [Audio Overview](overview.md)
- [Content Upload And Resolution](../content/content-upload-and-resolution.md)
- [OpenAI Audio Provider](../providers/openai-audio.md)
