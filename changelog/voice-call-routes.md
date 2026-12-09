# Twilio and LiveKit voice routes

This pre-1.0 change adds two runtime voice routes beside `AddWebRtcCalls` and `AddSipCalls`. Each answers its calls with `runtime.AnswerCallAsync` on the caller's channel, like every other route.

- `AddTwilioCalls(TwilioCarrierOptions, configure)` answers Twilio Media Streams calls and places outbound calls through Twilio's REST API. Pass Twilio's webhooks and media WebSocket to `runtime.CarrierCalls`. Twilio's marks confirm what the caller heard, so an interrupted answer keeps exactly the text that was played. It can be added once.
- `AddLiveKitCalls(LiveKitOptions)` answers participants in LiveKit rooms; join rooms with `runtime.LiveKitCalls`. With a SIP trunk set, it also places outbound calls. It needs libopus.

## Breaking

- `DialAsync` and `BridgeAsync` use the first route added that dials (SIP, Twilio, or LiveKit with a SIP trunk) when `VoiceOptions.Dialer` is not set. Before, only a SIP route was used.
- A dial through a route whose carrier assigns call IDs (Twilio) now works; it used to throw because the runtime set the call's ID itself.

See [Voice Calls](../guides/audio/voice-calls.md#routes).
