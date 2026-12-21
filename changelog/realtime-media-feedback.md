# RealtimeMedia feedback and congestion control

This pre-1.0 change adds repair and rate control to the RTP transport under every voice route. A browser call now carries transport-wide congestion control feedback, the Opus bitrate follows the bandwidth the transport measures, and a peer that closes its DTLS association ends its call at once. Voice calls behave as before, apart from the changes listed under [What you may notice](#what-you-may-notice). See [Voice Calls](../guides/audio/voice-calls.md).

## What changes for voice users

- A browser call's offer carries `transport-cc` feedback for Opus and the transport-wide sequence number header extension. The call sends and reads feedback every 50 to 100 ms, and estimates the bandwidth of its path.
- A peer that closes its DTLS association (`close_notify` or a fatal alert) ends the call at once as a remote hang-up (`CallEnd.RemoteHungUp`), where it waited for ICE consent to expire, up to 16 s, before. Whether a browser sends the close when its tab goes away is not verified.
- `CallFailure` gains `MediaCongested`, and the signaling contract gains `media_congested` (contract 3.1.0). A SIP or WebRTC call whose media the RFC 8083 circuit breaker stops ends with this failure (a SIP call sends BYE `Reason: Q.850;cause=42`). `@hpd/realtime-media-client` is 0.2.1, which knows the new reason; `connectVoice` in `@hpd-research/hpd-agent-client/voice` is unchanged.
- `AudioStatistics` has two more members, `AvailableBitrate` and `TargetBitrate`, both `long?`. Code that builds the record positionally adds them; code that reads its members by name needs no change.
- The metric `hpd.webrtc.unknown_ssrc.dropped` is `hpd.rtp.unknown_ssrc.dropped`. The meter name and the `hpd.call.*` metrics do not change.
- Nothing is kept under the old names.

## What you may notice

- The Opus encoder follows the transport's bandwidth estimate, between 6 kbit/s (12 kbit/s at 16 kHz and above) and its configured rate. On a healthy path the rate does not change.
- Calls to a peer that negotiates `nack` (a LiveKit subscriber leg, or another HPD peer) ask for lost packets. Chrome's offer carries no `nack` for Opus, so browser calls keep repairing loss with Opus in-band forward error correction.
- A WebRTC call whose circuit breaker stopped the transport fails with `media_congested`, as a SIP call does, also during a hold. A LiveKit room rejoins on a new peer connection, never resumes, and waits at least the breaker's restart interval; its calls are disconnected meanwhile.
- New `hpd.rtp.*` metrics report the bandwidth target, the round trip time, NACKs, RTX, padding, probes, feedback, and circuit breaker trips.
