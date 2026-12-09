# Realtime call audio

This pre-1.0 change lets a realtime model answer a call with its own voice. It adds `RealtimeCallSession` and the live `AssistantAudioDeltaEvent`. Nothing existing is removed.

A call on an agent whose transport is `Realtime` keeps one provider session for the whole call. The call adds a `RealtimeCallSession` to its channel as a capability. Every realtime turn on that channel runs on that session instead of the agent's own, and the call disposes it when it ends, which closes the provider session.

```csharp
var session = new RealtimeCallSession();          // 24 kHz PCM16 mono
channel.AddCapability(session);

await session.AppendAudioAsync(callerPcm, ct);     // stream the caller's audio
await session.CommitTurnAsync(messageId, ct);      // the caller's turn ended
// then send the turn's input to the channel with the same MessageId
```

`HPD-Agent.Voice` does this for you; use `RealtimeCallSession` directly only to build your own call handling.

- The provider session opens on the call's first turn, with that turn's instructions and tools. Audio appended before then is held, up to `MaxBufferedAudio`, and sent in order when it opens.
- The provider's own turn detection is off. The call decides when the caller's turn ended and calls `CommitTurnAsync`. The turn's user message gets the provider's transcript of the audio as its text, matched by the commit and the provider's input item.
- A response the call abandoned that has not ended after 5 s fails the next turn instead of colliding with it.

`AssistantAudioDeltaEvent` (`ASSISTANT_AUDIO_DELTA`) carries the model's speech for an assistant message as it streams: `MessageId`, `Audio`, `MediaType` (such as `audio/pcm;rate=24000`), `ResponseId` and `IsFinal`. It is live only: it is never written to the thread's history, where the message's text is its transcript. The generated TypeScript client includes it.

Other changes to realtime runs:

- Uploaded MP3 and WAV audio is decoded to 24 kHz PCM before it is sent (`AudioContent.ToRealtimeInputAudio`). PCM, PCMU and PCMA are sent as they are. Other formats, such as Ogg, are refused.
- A user message with no text is now stored in the thread in its place, so a transcript can fill it later. This is a call turn whose content is the caller's audio.

## Limits

Microsoft.Extensions.AI 10.11 has no response cancel, item truncate or input clear. When the caller talks over a realtime agent, playback is cut and history keeps what the caller heard, but the provider keeps generating and keeps the full reply in its own session.

A message that ends without model audio, such as the greeting or a tool's text, is spoken with the agent's text-to-speech client, whose voice can differ from the model's. Without one it is written but not spoken.

## Added

| Area | Added |
| --- | --- |
| Core | `RealtimeCallSession` (`DefaultSampleRate`, `SampleRate`, `MediaType`, `MaxBufferedAudio`, `IsOpen`, `AppendAudioAsync`, `CommitTurnAsync`, `DisposeAsync`) |
| Events | `AssistantAudioDeltaEvent`, live only |
| Realtime runs | MP3 and WAV uploads converted to PCM; empty user messages stored |
