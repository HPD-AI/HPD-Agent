# Read-Aloud

`VoiceConfig.ReadAloud` speaks the final reply of runs that are not calls, such as a chat app's read-aloud button or a reply to a voice note. It needs `HPD-Agent.Voice` (`AddVoice` on the runtime builder) and a text-to-speech client. On a call every reply is spoken whatever it says; see [Voice Calls](voice-calls.md).

```csharp
var assistant = new AgentConfig { Name = "assistant" }
    .WithOpenAI("gpt-5-mini")
    .WithOpenAITextToSpeech(model: "gpt-4o-mini-tts", voice: "alloy")
    .WithVoice(voice => voice with { ReadAloud = ReadAloudMode.WhenInputWasAudio });

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .AddVoice()
    .BuildAsync();
```

| `ReadAloud` | Spoken |
| --- | --- |
| `Off` (default) | Never. |
| `Always` | Every final reply. |
| `WhenInputWasAudio` | Only when the input the run answered contained audio, including an [uploaded file](speech-to-text-input.md) the agent transcribed. |

A run can turn it on for one reply:

```csharp
var chat = await runtime.OpenSessionAsync(sessionId);
await chat.RunAsync("Read me today's agenda",
    runConfig: new AgentRunConfig { Voice = new VoiceConfigOverrides { ReadAloud = ReadAloudMode.Always } });
```

The reply keeps its text; the audio is an artifact in the session's content store (WAV for raw audio, or the provider's own format such as MP3). `SpeechOutputArtifactCapturedEvent` names the message, the content ID, the media type and the duration. When synthesis fails, `SpeechOutputFailedEvent` says why and the reply stays text. Text is split and Markdown stripped as `VoiceConfig.Output` says.

## Related Reading

- [Voice Calls](voice-calls.md#read-aloud)
- [Audio Overview](overview.md)
- [ElevenLabs Audio Provider](../providers/elevenlabs-audio.md)
- [OpenAI Audio Provider](../providers/openai-audio.md)
