# OpenAI Audio Provider

The OpenAI audio provider contributes audio client families under the `openai` provider key.

Use it when an agent needs OpenAI speech-to-text, text-to-speech, or realtime audio clients in addition to ordinary chat setup.

## Package And Families

Reference the OpenAI audio provider package or project. The provider key is:

```text
openai
```

Source-confirmed client families:

| Family | Config slot |
| --- | --- |
| Speech to text | `Clients.SpeechToText` |
| Text to speech | `Clients.TextToSpeech` |
| Realtime | `Clients.Realtime` |

The OpenAI chat provider package and OpenAI audio provider package can share the same provider key because provider resolution is family-specific.

## Secrets

The OpenAI audio provider uses the same common OpenAI aliases:

```text
OPENAI_API_KEY
OPENAI_ENDPOINT
OPENAI_BASE_URL
```

Configuration keys such as `openai:ApiKey` can also be resolved by the provider secret system.

## Text To Speech

Configure text-to-speech through `Clients.TextToSpeech`. It speaks replies on [calls](../audio/voice-calls.md) and when [read aloud](../audio/text-to-speech-output.md).

In C# apps, the fluent helper configures the same `Clients.TextToSpeech` family slot:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Audio.OpenAI;
```

```csharp
var assistant = new AgentConfig()
    .WithOpenAITextToSpeech(
        model: "tts-1",
        voice: "nova",
        outputFormat: "mp3",
        configure: options => options.Speed = 1.0f)
    .WithVoice(voice => voice with { ReadAloud = ReadAloudMode.Always });
```

Source defaults include:

| Option | Default |
| --- | --- |
| Model | `tts-1` |
| Voice | `nova` |
| Format | `mp3` |

The provider metadata also lists newer TTS model ids such as `tts-1-hd` and `gpt-4o-mini-tts`.

TTS defaults live on the portable `TextToSpeechClientSettings` family fields:

```json
{
  "clients": {
    "textToSpeech": {
      "provider": {
        "key": "openai"
      },
      "modelName": "tts-1",
      "voiceId": "nova",
      "audioFormat": "mp3",
      "speed": 1.0
    }
  }
}
```

Source-confirmed portable TTS defaults:

| Option | Use it for |
| --- | --- |
| `ModelName` | TTS model; defaults to `tts-1` when omitted. |
| `VoiceId` | Default voice id; the provider default is `nova`. |
| `AudioFormat` | Default output format. |
| `Speed` | Speech speed. |

## Speech To Text

Configure speech-to-text through `Clients.SpeechToText`.

In C# apps, use the speech-to-text helper to transcribe callers and uploaded audio files with OpenAI:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Audio.OpenAI;
```

```csharp
var assistant = new AgentConfig()
    .WithOpenAISpeechToText(
        model: "whisper-1",
        configure: options => options.Prompt = "Technical support call");
```

The helper only selects the speech-to-text client family. `VoiceSettings.Uploads` decides when an uploaded file is transcribed; see [Uploaded Audio](../audio/speech-to-text-input.md).

Source defaults include:

| Option | Default |
| --- | --- |
| Model | `whisper-1` |

The provider metadata also lists `gpt-4o-transcribe` and `gpt-4o-mini-transcribe`.

Provider request options use `OpenAISttOptions` through `providerOptions`:

```json
{
  "clients": {
    "speechToText": {
      "provider": {
        "key": "openai"
      },
      "modelName": "whisper-1",
      "providerOptions": {
        "prompt": "Technical support call",
        "responseFormat": "json"
      }
    }
  }
}
```

Source-confirmed STT request options:

| Option | Use it for |
| --- | --- |
| `ModelName` | STT model; defaults to `whisper-1` when omitted. |
| `prompt` | Provider transcription prompt. |
| `temperature` | Provider transcription temperature. |
| `responseFormat` | Provider response format. |
| `timestampGranularities` | Timestamp granularities. |
| `includeLogprobs` | Include log probabilities when supported. |
| `keywords` | Literal vocabulary hints for retained realtime transcription. |
| `realtimeDelay` | Retained transcription delay. |

## Realtime

OpenAI realtime support is present in source under `Clients.Realtime`. Source defaults include:

In C# apps, the realtime helper configures the realtime family. It does not select the realtime transport, so set that too:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Audio.OpenAI;
```

```csharp
var assistant = new AgentConfig()
    .WithOpenAIRealtime(model: "gpt-realtime")
    .WithTransport(AgentModelTransportMode.Realtime);
```

| Option | Default |
| --- | --- |
| Model | `gpt-realtime` |

Use realtime with `AgentModelTransportMode.Realtime`, set on the run, the agent (`WithTransport`), or the runtime (`WithDefaultTransport`). Without one, runs use chat. See [Realtime Audio](../audio/realtime-audio.md#enable-realtime-transport). The ordinary chat path and finite speech-to-text path are separate from native realtime transport.

Provider-specific realtime options use `OpenAIRealtimeConfig` through `ProviderConfig`:

```json
{
  "clients": {
    "realtime": {
      "provider": {
        "key": "openai"
      },
      "modelName": "gpt-realtime",
      "providerConfig": {
        "organizationId": "org_...",
        "projectId": "proj_..."
      }
    }
  }
}
```

Source-confirmed realtime provider configuration:

| Option | Use it for |
| --- | --- |
| `organizationId` | OpenAI organization id. |
| `projectId` | OpenAI project id. |

## C# Construction Options

The fluent helpers are the shortest path. Manual typed config is still useful when you are dynamically composing family configs or loading part of the setup outside normal builder code:

```csharp
using HPD.Agent;
using HPD.Agent.Providers;
using HPD.Agent.Providers.Audio.OpenAI;
```

```csharp
var tts = new TextToSpeechClientSettings
{
    Provider = new HPD.Agent.Providers.ProviderReference { Key = "openai" },
    ModelName = "tts-1",
    VoiceId = "nova",
    AudioFormat = "mp3",
    Speed = 1.0f
};
```

## Related Reading

- [Audio Overview](../audio/overview.md)
- [Voice Calls](../audio/voice-calls.md)
- [Read-Aloud](../audio/text-to-speech-output.md)
- [Uploaded Audio](../audio/speech-to-text-input.md)
- [Realtime Audio](../audio/realtime-audio.md)
- [Provider Families](../../reference/provider-families.md)
