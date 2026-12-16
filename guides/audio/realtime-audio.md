# Realtime Audio

Realtime audio uses a realtime model transport instead of the ordinary chat transport. The provider receives realtime-compatible audio and streams text, audio, transcript, usage, lifecycle, and tool-call updates through the agent turn.

Use realtime audio when the model/provider should own the live audio interaction. Use [Uploaded Audio](speech-to-text-input.md) for audio files sent to a chat model, and [Voice Calls](voice-calls.md) to answer calls with a realtime model.

## Enable Realtime Transport

Realtime is explicit. Configuring a realtime client does not select it: a run uses the first transport that is set, in this order.

| Where | How |
| --- | --- |
| The run | `AgentRunConfig.Clients.Transport` (`clients.transport` in a run document) |
| The agent | `WithTransport(...)`, or `clients.transport` in the agent definition |
| The runtime | `AgentRuntimeBuilder.WithDefaultTransport(...)`, for every agent that sets none |
| Otherwise | `Chat` |

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Audio.OpenAI;
```

```csharp
var assistant = new AgentConfig()
    .WithOpenAIRealtime("gpt-realtime")
    .WithTransport(AgentModelTransportMode.Realtime);
```

Or for one run:

```csharp
var result = await runtime.RunAsync(
    input,
    runConfig: new AgentRunConfig
    {
        Clients = new AgentClientsConfigOverrides
        {
            Transport = AgentModelTransportMode.Realtime,
            Realtime = new RealtimeClientConfigOverrides
            {
                Provider = new HPD.Agent.Providers.ProviderReference
                {
                    Key = "openai"
                },
                ModelName = "gpt-realtime"
            }
        }
    });
```

In a definition or run document, the transport is a name:

```json
{ "clients": { "transport": "realtime" } }
```

`"chat"` and `"realtime"` are the only values. Numbers and any other name are refused.

Subagents do not inherit the transport of the agent that calls them. Each one uses its own run setting, its own definition, the runtime default, then `Chat`.

When the transport's client is missing, the run fails with a client setup diagnostic (`MessageTurnErrorEvent.ClientSetup`):

| Code | When |
| --- | --- |
| `transport.chat_client_required` | The transport is `Chat`, no chat client is configured, and a realtime client is. The guidance says how to set the transport to `Realtime`. |
| `transport.realtime_client_required` | The transport is `Realtime` and no realtime client is configured. |

Applications can also provide a realtime client directly for tests or custom transports.

## Send Compatible Audio

Native realtime input accepts PCM, PCMU or PCMA. An uploaded MP3 or WAV is converted to PCM before it is sent; you can also convert it yourself:

```csharp
using HPD.Agent;
using Microsoft.Extensions.AI;
```

```csharp
var audio = AudioContent.Wav(wavBytes).ToRealtimeInputAudio();

await runtime.RunAsync(new UserMessagesInputEvent
{
    Messages =
    [
        new ChatMessage(ChatRole.User, [audio])
    ],
    RunConfig = new AgentRunConfig
    {
        Clients = new AgentClientsConfigOverrides
        {
            Transport = AgentModelTransportMode.Realtime
        }
    }
});
```

Other formats, such as OGG or WebM, are refused on the realtime transport.

Realtime input can still be mixed input. A message may contain typed text and audio; the text remains part of the turn while the realtime model hears the audio. `VoiceConfig.Uploads` does not apply on the realtime transport: the model always gets the audio. To transcribe uploaded audio before a chat turn, see [Uploaded Audio](speech-to-text-input.md).

## Realtime Tool Calls

Realtime model turns use the same agent tool execution surface as chat turns. Tool calls emitted by the realtime provider are executed by the agent runtime, wrapped by middleware, persisted as tool call/result content, and submitted back to the realtime session before the next response is requested.

That means existing tool middleware, permissions, function execution context, background work, and custom events still matter in realtime turns.

## Transcripts And Thread History

Realtime can emit user audio transcript deltas, completed transcripts, and failed transcript events. A delta carries the message's transcript so far, not an increment. Completed transcript text can be projected back into the user message and thread history. The durable default is still text, not raw audio.

Assistant text from realtime responses is also part of the thread projection path. Provider-owned assistant audio is not the same path as post-turn final-text TTS.

The realtime session gets the same history a chat model would: the messages of the run, after history reduction and middleware. A new session (the first realtime turn on a thread, or a call continuing a conversation) is given all of them, in order, as conversation items: text for user, assistant and system messages, an earlier audio message as its transcript, and tool calls and results as function call items. A later turn on the same session sends only the messages the session has not seen; its own replies, and the tool results it was sent, are not sent again. The model answers the session's conversation, not a separate input. When a run on the agent's own session (outside a call) is about another thread, the agent opens a new session for it.

## Calls

`HPD-Agent.Voice` answers phone and browser calls with a realtime model when the agent's transport is `Realtime`. See [Voice Calls](voice-calls.md).

## Related Reading

- [Voice Calls](voice-calls.md)
- [Audio Overview](overview.md)
- [OpenAI Audio Provider](../providers/openai-audio.md)
- [Tool And Function Events](../events/tool-and-function-events.md)
