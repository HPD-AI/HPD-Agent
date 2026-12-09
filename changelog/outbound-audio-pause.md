# Outbound audio pause

This pre-1.0 change adds pause and resume to HPD-RealtimeMedia's `AudioCall` playback, and uses it for SIP hold and for LiveKit media loss. Voice calls use it for barge-in. The SIP and LiveKit changes alter what a running playback does during a hold or a media loss.

`PauseOutboundAudioAsync` stops the running playbacks (`PlayAsync`) without ending them. The outbound path, and a carrier's buffer, drop what was queued, and each playback keeps the audio of its own that had not played. `ResumeOutboundAudio` sends the kept audio first and goes on with the same playback. The playback timeline stays continuous, so what played is still exact.

```csharp
var pause = await call.PauseOutboundAudioAsync(ct);   // pause.PausedAt, pause.Held, pause.Paused
// ...
call.ResumeOutboundAudio();                           // true when a pause ended
```

While paused:

- `ClearOutboundAudioAsync` ends the playbacks as `Cleared` at the pause point and discards the kept audio.
- The call ending ends them as `CallEnded`, with the pause point as what played. A playback's own cancellation ends it as `Canceled` the same way.
- A `PlayAsync` started while paused writes nothing until the pause ends.
- Marks in the paused audio stay pending and are reached after the resume.
- Frames written straight to `OutboundAudio` are not paused.

Pausing while paused returns the pause in effect. With nothing playing it does nothing and returns `Paused` false. `AudioCallPlayback.IsPaused` says whether a pause is in effect, and `ReadEventsAsync` reports `AudioPlaybackEventKind.Paused` and `Resumed`. The pause point is as exact as the call's `Playback.Accuracy`.

## SIP hold and LiveKit media loss

A call kind can pause playback for itself, separately from the application, with the protected `PauseOutboundAudioForCallKindAsync` and `ResumeOutboundAudioForCallKind`. Playback goes on once neither holds it.

- **SIP hold.** While `SipAudioCall.HoldAsync` holds the call, running playbacks pause with their unplayed audio kept, and a playback started meanwhile waits. `ResumeAsync` lets them go on, unless the application paused them too. Before, audio played during a hold was dropped and reported as played.
- **LiveKit.** While the room's media is down, playbacks pause the same way and go on after the rejoin. Before, they kept writing and their audio was dropped, so the participant heard a gap. Frames written straight to `OutboundAudio` meanwhile are still dropped and reported as not played.

## Added and changed

| Before | After |
| --- | --- |
| — | `AudioCall.PauseOutboundAudioAsync` returning `AudioPlaybackPause(PausedAt, Held, Paused)`, and `AudioCall.ResumeOutboundAudio` |
| — | `AudioCallPlayback.IsPaused`; `AudioPlaybackEventKind.Paused` and `Resumed` |
| — | Protected `AudioCall.PauseOutboundAudioForCallKindAsync` and `ResumeOutboundAudioForCallKind`, for call kinds |
| A playback during a SIP hold kept writing; its audio was dropped and reported as played | It pauses until the hold ends |
| A playback while LiveKit media was down kept writing into a gap; its audio was lost | It pauses until the media is back |
