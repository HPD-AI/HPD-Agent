# Voice calls on a thread

This pre-1.0 change lets a call join a thread your application already owns, so a user can switch from typing to talking in the same conversation. See [Calls On A Thread](../guides/audio/voice-calls.md#calls-on-a-thread).

```csharp
await runtime.AnswerCallAsync(call, new ThreadKey(sessionId, "main"), agentId: "support", cancellationToken);
```

## What it does

- The call continues the thread's history. Each spoken turn is written to the thread like a typed one, and the agent hears the call with the text turns before it.
- The call gets a channel of its own, keyed `("call", callId)`, attached to the thread and not kept after the call.
- The named agent answers every turn of the call. With no agent, the agent is chosen once when the call opens, as for any call: `VoiceOptions.Route`, then `Binding`, then the default agent.
- A thread has one live call at a time.

## New API

| Where | What |
| --- | --- |
| `HPD-Agent.Voice` | `runtime.AnswerCallAsync(AudioCall call, ThreadKey thread, string? agentId = null, CancellationToken)` |
| `HPD-Agent.Voice` | `runtime.AnswerWebRtcOfferAsync(offer, caller, thread, agentId?, endpoint?, ct)`: answers a browser offer with a call on the thread, after checking the thread and agent. It uses `runtime.WebRtcCalls`, or the `endpoint` of a route you host. A call that joins a thread already holding messages is not greeted (`CallStartedContext.ContinuesConversation`). |
| `HPD-Agent.Voice.AspNetCore` | `MapVoiceCalls` maps `POST`, `PATCH` and `DELETE /sessions/{sessionId}/threads/{threadId}/voice` when a WebRTC route is added (`VoiceCallsEndpointRouteBuilderExtensions.ThreadCallPattern`). `POST` takes the WebRTC offer and an optional `agentId` query parameter, and returns `{sdp, type, pc_id}`. Its returned conventions now cover these routes too. |
| HPD RealtimeMedia | `WebRtcAudioCallEndpoint.HandleOfferAsync(request, caller, AudioCallHandler handler, ct)` and `AudioCallHost.AdmitAsync(id, route, create, handler, ct)`: an offer can say which handler runs its call. `WebRtcRoute`, resolvable with `GetServices<WebRtcRoute>()`, gives a route's endpoint, options and `IdentifyCaller(HttpContext)`. |
| TypeScript | `@hpd-research/hpd-agent-client/voice`: `connectVoice(client, { sessionId, threadId, agentId })` returns a `VoiceCall` with `transcript`, `text`, `request`, `state` and `event` events, and `respond`, `interrupt`, `hangUp` and `thread`. `@hpd/realtime-media-client` is an optional peer dependency used only by this entry point. `HpdTransport` gains `resolveUrl`, `clientHeaders` and `clientFetch`. |

Refusals: `AnswerCallAsync` throws `InvalidOperationException` for a missing session or thread, no agent, or a thread with a live call, and `KeyNotFoundException` for an unknown agent. The offer methods throw `AudioCallException` (`NotFound`, `InvalidRequest`, `InvalidState`), which the HTTP route returns as `application/problem+json`.

Nothing existing changes behaviour: calls that name no thread still use the caller's channel.
