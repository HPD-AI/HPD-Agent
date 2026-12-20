# RealtimeMedia 3.0

This pre-1.0 change renames the call model that voice calls run on. `AudioCall` is now `Call`, so one call type can carry more than audio later. Voice calls behave as before, apart from the changes listed under [What you may notice](#what-you-may-notice). See [Voice Calls](../guides/audio/voice-calls.md).

```csharp
// Before
await runtime.AnswerCallAsync(audioCall, ct);
await audioCall.SendDtmfAsync("1", cancellationToken: ct);

// After
await runtime.AnswerCallAsync(call, ct);
await call.Dtmf.SendAsync("1", cancellationToken: ct);
```

## What changes for voice users

- `AddWebRtcCalls` takes `WebRtcCallOptions` (was `WebRtcAudioCallOptions`). `AddSipCalls`, `AddTwilioCalls` and `AddLiveKitCalls` keep their names and take the renamed route options.
- `runtime.AnswerCallAsync` takes a `Call` (was `AudioCall`), in both overloads. A handler you own for a call host is a `CallHandler` (was `AudioCallHandler`), and the host is `CallHost` (was `AudioCallHost`).
- The offer methods and the thread routes throw `CallException` (was `AudioCallException`). The `NotFound`, `InvalidRequest` and `InvalidState` reasons are unchanged.
- The WebRTC endpoint is `WebRtcCallEndpoint` (was `WebRtcAudioCallEndpoint`).
- The route packages move from `HPD-Audio.*` to `HPD-Calls.*`: `HPD-Calls`, `HPD-Calls.Rtp`, `HPD-Calls.WebRTC`, `HPD-Calls.Sip`, `HPD-Calls.Carriers`, `HPD-Calls.Carriers.Twilio` and `HPD-Calls.LiveKit`. Namespaces follow (`HPD.Calls.*`). `HPD-Audio.Bridging` keeps its name.
- A call's audio and DTMF are on members of the call. Code that uses a call directly moves from `call.InboundAudio`, `call.OutboundAudio`, `call.PlayAsync` and the other audio members to `call.Audio.Inbound`, `call.Audio.Outbound`, `call.Audio.PlayAsync` and the matching names, and from `call.SendDtmfAsync` and `call.ReadDtmfAsync` to `call.Dtmf.SendAsync` and `call.Dtmf.ReadAsync`.
- `call.Media` says what a call carries (`CallMediaKinds`). Every route carries `Audio`.
- `CallFailure` gains `MediaNotSupported`, and the signaling contract gains `media_not_supported`. Voice calls are audio only, and a route is never asked for another kind of media.
- In ASP.NET, `MapCalls` replaces `MapAudioCalls`, and the host's health check is named `calls-host` (was `audio-calls-host`).
- The signaling contract is 3.0.0 (`hpd-realtime-media-v3`). Paths, operation IDs and message shapes are unchanged, so an existing browser client keeps working against the same routes. The problem type is `CallProblem` (was `AudioCallProblem`).
- In TypeScript, `@hpd/realtime-media-client` 0.2.0 renames `RealtimeAudioCall` to `RealtimeCall`, with `RealtimeCallOptions`, `RealtimeCallState` and `RealtimeCallStats`. `connectVoice` in `@hpd-research/hpd-agent-client/voice` uses it, and its own API is unchanged.

Nothing is kept under the old names. The meter, activity source and metric names (`HPD.RealtimeMedia`, `hpd.call.*`) do not change.

## What you may notice

- A browser call's offer carries `a=extmap-allow-mixed`.
- Each connection sends one combined RTCP report. A LiveKit call used to send several.
- Packets are limited to 1200 bytes (was 1500). Voice packets are far smaller.
- A sender that stops sending falls back to receiver reports after two report intervals, as RFC 3550 §6.3.8 says.
- A WebRTC renegotiation that stops sending ends a DTMF digit in progress with its end packets.
- Packets with an unknown payload type are dropped without concealment.
- The send queue of an ICE-TCP connection is bounded in bytes.
- A race between pausing playback and the audio already queued is fixed.
- LiveKit connections use server v1.14.1 and SIP service v1.29.0. The protocol version sent stays 18.

## How a call is judged dead

- **Browser and LiveKit calls** end on ICE consent freshness (RFC 7675): degraded after 8 s without a reply, failed after 16 s, so the call becomes `Disconnected` and then fails with `IceFailed`. A LiveKit call resumes, then rejoins. They do not end on RTP silence, because a muted browser track, a paused microphone, DTX and an absent LiveKit publisher all send nothing while the call is healthy.
- **SIP calls** end on RTP inactivity: 30 s without media at the start, 15 s once media has flowed, and not while the call is on hold. SIP has no consent mechanism, and a far end that dies without a BYE is only noticed this way.
- A browser tab that closes without a data channel is noticed by consent expiry, up to 16 s later. Reacting to the DTLS close alert is planned.

Video is not part of this change. A video request is refused with `NotSupportedException`, and a video section in a browser's offer is answered with port 0.
