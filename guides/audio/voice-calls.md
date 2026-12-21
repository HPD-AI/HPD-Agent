# Voice Calls

`HPD-Agent.Voice` is the audio package. It answers phone and browser calls with your runtime's agents. Each caller is one [runtime channel](../channels/overview.md), so each call continues the caller's conversation, and the agent is an ordinary agent.

Settings live in three places:

| What | Where |
| --- | --- |
| How the agent behaves on a call: greeting, approvals, read-aloud, barge-in, end of turn, output | `AgentConfig.Voice`, set with `WithVoice` |
| Who answers callers, in which session, and what their speech does to a running turn | `AddVoice(options => ...)` on the runtime builder |
| Phone lines and browser calls | Route extensions: `AddWebRtcCalls`, `AddSipCalls`, `AddTwilioCalls`, `AddLiveKitCalls`, or `AddVoiceCalls` in ASP.NET |

## Configure The Agent

```csharp
using HPD.Agent;

var support = new AgentConfig { Name = "support" }
    .WithOpenAI("gpt-5-mini")
    .WithVoice(v => v with { Greeting = "Hi, this is Acme support." });
```

`VoiceConfig` has these members. Each has a default, so `WithVoice()` alone turns voice behaviour on with the defaults.

| Member | Default | Meaning |
| --- | --- | --- |
| `Enabled` | `true` | `false` refuses calls to this agent. |
| `Greeting` | `null` | A fixed line said when a call starts. Null says nothing. See [Greeting](#greeting). |
| `GreetingRedialWindow` | 2 min | A call that starts this soon after the caller's last call ended is not greeted again. `0` greets every call that does not continue a conversation. |
| `Approvals` | `SpeechOrDtmf` | How the caller answers a permission request: `Off`, `Speech`, or `SpeechOrDtmf` (also by keypad). See [Approvals](#approvals). |
| `ApprovalTimeout` | 15 s | How long the caller has to answer a permission request before it is denied. |
| `ReadAloud` | `Off` | Whether replies outside calls are also spoken: `Off`, `Always`, or `WhenInputWasAudio`. See [Read-Aloud](#read-aloud). |
| `BargeIn` | on, 300 ms, 0 words, resume after 2 s | Whether the caller can talk over the agent, how long they must speak (`MinSpeech`) and how many words they must say (`MinWords`) to interrupt it. With `ResumeAfterFalseInterruption` (the default), barge-in pauses the agent where the caller stopped hearing it. If the caller's turn is a real interruption (at least `MinWords` words and not a backchannel), the agent's speech is cut, its reply in history becomes what the caller heard, and then the turn is sent. If no turn comes and the caller is quiet for `FalseInterruptionTimeout`, the agent resumes from where it paused. With `ResumeAfterFalseInterruption` off, barge-in cuts the agent at once. On a realtime agent the caller's words are not known when the turn ends (their transcript comes with the reply), so any turn counts as an interruption. If the call ends while the agent is speaking or paused, history keeps what the caller heard. |
| `Turn` | 300 ms / 1.5 s / 0.5 / 1 s | Silence after a complete turn, silence after an incomplete one, the end-of-turn score that counts as complete, and `TranscriptWait`: how long, from the end of speech, a finished turn waits for the final transcript before the latest interim text is sent. A final transcript that arrives after its turn was sent is dropped. A turn that ends in a hesitation ("Yeah, um") sounds unfinished whatever its score, so it waits twice `IncompleteSilence`. With `IgnoreBackchannels`, a turn of nothing but hesitation ("Um,") is not sent. |
| `Turn.Commits` | `Local` | Who cuts the caller's speech into final transcripts: `Local` (the call's voice activity detection, at each end of speech) or `Provider` (the speech-to-text provider's own turn detection, tuned in that provider's options under `Clients.SpeechToText`). Calls on a realtime model ignore it. |
| `Turn.CommitTimeout` | 5 s | How long a commit waits for its final transcript before it is let go. The turn itself waits at most `TranscriptWait`. |
| `Turn.Preemptive` | on, 3 attempts, 10 s, 5 s | Preemptive replies: the reply is started on a final transcript, before the end of the turn is confirmed. `Enabled`, `MaxAttempts` (per caller turn), `MaxSpeechDuration` (no preemptive reply once the caller has spoken longer) and `Timeout` (a reply not taken in time is withdrawn). See [Reply Latency](#reply-latency). |
| `Output` | sentences, spoken | How replies are split for speech (`Chunking`, `MaxChunkCharacters`), whether Markdown is stripped, and `TranscriptTiming`: when the agent's live transcript gets its text. `Spoken` (default) releases it as the audio plays; `Generated` releases it as the model writes it. Each sentence goes to speech as soon as its end mark arrives. |
| `Recording` | off | Whether the call's audio (`CallAudio`) and the spoken replies (`ReplyAudio`) are kept. See [Recording](#recording). |
| `Uploads` | transcribe | What a run does with an audio file sent in a message (not a call): `Handling` is `Transcribe`, `ReferenceOnly`, `Reject` or `SendToModel`. See [Uploaded Audio](speech-to-text-input.md). |

In agent JSON the section is `voice`. Enum values are names, such as `"speechOrDtmf"`, and unknown fields are refused:

```json
{
  "name": "support",
  "voice": {
    "greeting": "Hi, this is Acme support.",
    "readAloud": "whenInputWasAudio",
    "turn": { "completeSilence": "00:00:00.4" }
  }
}
```

A run can override the agent's settings with `AgentRunConfig.Voice` (`VoiceRunConfig`). Each member is optional and replaces the agent's value, or its whole section. The greeting, its redial window and the approval timeout have no run override: they act when no run is going.

### Greeting

`Greeting` is said when a call starts, before the caller is heard, without a model call. It is stored in the conversation as the agent's message, like any reply. The first call is greeted. A call that continues a conversation is not (`CallStartedContext.ContinuesConversation`): a later call from a caller who said something on an earlier call, since it continues their conversation, and a call that joins a thread already holding messages ([Calls On A Thread](#calls-on-a-thread)). This is the same on a chat and a realtime model. A later call whose thread holds only greetings (the caller never spoke) is greeted, unless it starts within `GreetingRedialWindow` of the caller's last call ending: a dropped call redialled carries on without a second greeting. The window is measured from this process's memory, so the first call after a restart is greeted.

If the caller talks over the greeting, the greeting stops, and the stored message becomes the part the caller heard.

On a [realtime model](realtime-audio.md), the greeting is spoken with the agent's text-to-speech client (`Clients.TextToSpeech`), through the call's own audio output: the exact text, with no model call, cut and paused like the model's speech. The same voice speaks any other message that ends without model audio, such as a tool's or workflow's text. Its voice can differ from the realtime model's. Without a text-to-speech client the greeting is written but not spoken.

For a greeting that depends on who called, remove the built-in one and write your own hook (see [Call Middleware](#call-middleware)).

### Approvals

When the agent asks for permission to use a tool during a call, the caller is asked aloud, for example *"I need your permission to use Delete files. Press 1 or say yes to approve. Press 2 or say no to deny."*

| `Approvals` | The caller answers by |
| --- | --- |
| `Off` | Not at all: the caller is told someone else must approve, and the request waits for your dashboard or another channel. |
| `Speech` | Saying yes or no, or a choice's name. |
| `SpeechOrDtmf` | Speech, or the keypad on a phone line. Browser calls are not offered keys. |

- While a request is open, the caller's turns answer it and do not go to the agent.
- An unclear answer is asked again once; a second unclear answer, or silence for `ApprovalTimeout`, denies the request.
- The answer is given with `RespondAsync`, with the caller as the responder. An answer from anywhere else first (a dashboard, another channel) wins, and the spoken prompt stops.
- Requests are asked one at a time, oldest first.
- The caller's answer is matched by code (yes and no words, a choice's name or number), never by the model, and it is not a turn the model replies to. The thread stores no message for it, though its `UserAudioTranscript*` events are published so a client can show what the caller said.

On a [realtime model](#on-a-realtime-model) the caller answers by voice too, on browser and phone calls alike:

- The caller's speech goes to the realtime session as an answer, not a turn, so the model does not reply to it. The call waits about 3 seconds for the provider's transcript of it; no transcript in that time, or a failed one, counts as unclear.
- Before the answer is given, it is removed from the model's conversation (OpenAI `conversation.item.delete`), so the model's context holds the tool call and its result, as the thread does. A provider that cannot remove items keeps the answer in the model's context; the answer still counts.
- If the request is answered elsewhere while the caller is speaking, their words are an ordinary turn and the model replies to them.
- The prompt is spoken with the agent's text-to-speech client (`Clients.TextToSpeech`); without one it is not spoken, and the caller can still answer.

### Read-Aloud

`ReadAloud` speaks the reply of runs that are not calls, such as a chat app's read-aloud button or a reply to a voice note. On a call every reply is spoken whatever it says.

| `ReadAloud` | Spoken |
| --- | --- |
| `Off` | Never. |
| `Always` | Every final reply. |
| `WhenInputWasAudio` | Only when the input the run answered contained audio. |

The reply is synthesized with the agent's text-to-speech client and kept in the session's content store: WAV for raw audio, or the provider's own format (such as MP3). A stored `SpeechOutputArtifactCapturedEvent` names the message, the content ID, the media type and the duration; read the audio with the content store. The message keeps only its text, so the model never reads the audio back. If synthesis fails, a `SpeechOutputFailedEvent` is sent and the reply stays text.

```csharp
var chat = await runtime.OpenSessionAsync(sessionId);
await chat.RunAsync("Read me today's agenda",
    runConfig: new AgentRunConfig { Voice = new VoiceRunConfig { ReadAloud = ReadAloudMode.Always } });
```

### On A Realtime Model

When the agent's transport is `Realtime` ([Realtime Audio](realtime-audio.md)), the call streams the caller's audio into one realtime session and plays the model's audio as it arrives. The call, not the provider, decides when the caller's turn ends: the provider's own turn detection is off, the same voice activity and end-of-turn detection as a chat call ends the turn under `Turn` (`Turn.Commits` and `TranscriptWait` do not apply), and the model answers only the turns the call sends.

A call that continues a conversation (a caller's later call, or a call on a thread) starts a new realtime session, and gives it the conversation so far before the caller's first turn: every message the agent's model would get on a chat call (after history reduction), in order. The caller's lines and the agent's replies go as text (a spoken turn as its transcript), and tool calls and their results as the provider's function call items. Then each turn adds only what is new. The provider trims the oldest of it when the conversation outgrows the model's context (OpenAI: the session's `truncation`, on by default).

The call always asks the provider to transcribe the caller. `Clients.Realtime.Transcription` chooses the transcription model, language and prompt; without it the provider's default is used (OpenAI: `gpt-live-transcribe`). The transcript becomes the text of the caller's message in history and streams as the same `UserAudioTranscript*` events as on a chat call. The agent's live transcript is the model's transcript of its own speech, as the same `SpeechOutputProgressEvent`s, under `Output.TranscriptTiming`.

## Answer Calls

```csharp
using HPD.Agent.Voice;

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("support", support, isDefault: true)
    .AddVoice()
    .AddSipCalls(sipOptions)
    .BuildAsync();
```

`AddVoice` gives each caller one channel, keyed `("call", caller)`. The caller is the number, SIP URI or user ID of the other party: who called in, or who was called. A call whose party has no identity gets a channel of its own. A caller has one live call at a time; a second call from the same caller while the first is live is hung up.

`VoiceOptions` sets the channel's options:

| Option | Default | Meaning |
| --- | --- | --- |
| `Binding` | the default agent, on the session's first thread | Who answers. |
| `Route` | none | Chooses who answers the call, by lookup. It runs once when the call opens, with no input. |
| `Session` | a new session | The session of a caller's first call. |
| `WhenBusy` | `Interrupt` | What the caller's speech does while the agent is still answering. |
| `Persist` | `true` | Keep the caller's key, so their next call continues the conversation. |
| `CallStartedTimeout` | 5 s | How long the caller's first turn waits for the call-started hooks. |
| `Host` | defaults | Options of the call host the runtime owns. |
| `Dialer` | the first route added that dials, else the services' dialer | What `DialAsync` places calls with. |

```csharp
.AddVoice(o =>
{
    o.Binding = new ChannelBinding.Agent("support");
    o.Session = async key => (await crm.FindByPhoneAsync(key.Value))?.CallSessionId;
})
```

The agent that answers a call is fixed for the whole call: the binding or `Route` is resolved once when the call opens, and every turn of that call goes to that agent. The call's greeting, settings and speech clients come from that agent. The next call from the same caller resolves again. A workflow binding has no single agent, so a call bound to one is not heard or spoken; bind calls to an agent.

### Routes

| Route | Use |
| --- | --- |
| `AddWebRtcCalls(WebRtcCallOptions)` | Browser calls. Pass the browser's offers, candidates and hang-ups to `runtime.WebRtcCalls` from your signalling endpoint. |
| `AddSipCalls(SipEndpointOptions)` | Phone calls over SIP trunks. The endpoint starts with the runtime and places outbound calls. |
| `AddTwilioCalls(TwilioCarrierOptions, configure)` | Phone calls through Twilio Media Streams. Pass Twilio's webhooks to `runtime.CarrierCalls.HandleWebhookAsync`, and its media WebSocket to `AuthorizeMediaSocket` and `RunMediaSocketAsync`. Outbound calls go through Twilio's REST API, which assigns each call's ID. Twilio's marks confirm what the caller heard, so an interrupted answer keeps exactly the text that was played. Added once; `configure` sets the carrier endpoint's other options. |
| `AddLiveKitCalls(LiveKitOptions)` | Participants in LiveKit rooms. The rooms in `LiveKitOptions` are joined when the runtime starts, and others with `runtime.LiveKitCalls.JoinAsync`; each remote participant is a call that ends when they leave. With `LiveKitOptions.Sip` set, outbound calls are placed through LiveKit's SIP trunk. LiveKit's audio is Opus, so `LiveKitOptions.Calls` must offer Opus: `RealtimeMediaDefaults.LiveKit` (package `HPD-RealtimeMedia`) does, with the libopus that package bundles. |
| `runtime.AnswerCallAsync(call)` | Any other host: run it as the handler of an `CallHost` you own. |
| `runtime.AnswerCallAsync(call, thread, agentId)` | A call that joins a thread you own: see [Calls On A Thread](#calls-on-a-thread). |

Every route answers its calls with `runtime.AnswerCallAsync`, on the caller's channel, so a call behaves the same whichever route it came in on. Routes start with the runtime and stop with it. `DialAsync` and `BridgeAsync` use the first route added that dials (SIP, Twilio, or LiveKit with a SIP trunk) unless `VoiceOptions.Dialer` is set.

How a call is judged dead depends on the route. Browser and LiveKit calls end on ICE consent freshness (degraded after 8 s, failed after 16 s), not on RTP silence, because a muted microphone sends nothing while the call is healthy. A browser that closes its DTLS association, with `close_notify` or a fatal alert, ends the call at once as a remote hang-up instead of waiting for consent to expire; whether a closed tab sends one is not verified. SIP calls end on RTP inactivity (30 s at the start, 15 s once media has flowed, not while on hold), since a far end that dies without a BYE is noticed only that way. A SIP or browser call also ends when the RFC 8083 circuit breaker stops its media, because the far end's RTCP stopped, it received nothing, or the loss it reports says the send rate is far beyond what the path carries: the call fails with `media_congested` (a SIP call also sends BYE with Q.850 cause 42, even on hold). A LiveKit room rejoins on a new peer connection instead.

The options each route takes (`WebRtcCallOptions`, `SipEndpointOptions`, `TwilioCarrierOptions`, `LiveKitOptions`), and setting up a SIP trunk, Twilio's webhooks, LiveKit rooms, firewalls and relays, are documented in the RealtimeMedia docs. <!-- TODO: link RealtimeMedia docs: guides/call-options.md (WebRTC options), guides/firewalls-and-ports.md, guides/turn-and-relay.md; SIP, Twilio and LiveKit have no page there yet -->

### ASP.NET

```csharp
using HPD.Agent.Voice;
using HPD.Agent.Voice.AspNetCore;

builder.Services.AddHPDAgentRuntime(r => r
    .AddAgent("support", support, isDefault: true)
    .AddVoice());

builder.Services.AddVoiceCalls()
    .AddWebRtc()
    .AddTwilio(builder.Configuration.GetSection("Twilio"));

var app = builder.Build();
app.UseWebSockets();
app.MapVoiceCalls();   // WebRTC signalling and carrier webhooks
```

`AddVoiceCalls` adds the application's one call host, whose calls the hosted runtime answers; add the routes to the builder it returns. Pass a runtime name to answer with a named runtime.

How the routes are mapped and secured in ASP.NET Core is in the RealtimeMedia docs (ASP.NET Core). <!-- TODO: link RealtimeMedia docs: guides/aspnet-core.md -->

### Outbound Calls

```csharp
var call = await runtime.DialAsync("+15551234567", new ChannelBinding.Agent("sales"));
```

The call is answered on this side like an incoming one, on the channel `("call", "+15551234567")`, by the binding you pass.

How a call is placed, and the progress and outcomes it reports, are in the RealtimeMedia docs (Place A Call). <!-- TODO: link RealtimeMedia docs: guides/place-a-call.md -->

## Calls On A Thread

A call can join a thread your application already owns, such as a chat the user is typing in. The call continues the thread's history: the agent hears the call with the text turns before it, and every spoken turn is written to the thread like a typed one.

```csharp
// Your own call host, or any route: the handler names the thread.
await runtime.AnswerCallAsync(call, new ThreadKey(sessionId, threadId), agentId: "support", cancellationToken);
```

The call gets a channel of its own, keyed `("call", callId)` and attached to the thread, and the key is not kept after the call. The agent you name answers every turn of the call. With no agent, the call's agent is chosen once, when the call opens, as for any call: `VoiceOptions.Route` (its context has the call's key and the thread as scope), else `VoiceOptions.Binding`, else the default agent.

The session, the thread and a named agent must exist. A thread has one live call at a time: a second call on it is refused until the first ends. `AnswerCallAsync` throws `InvalidOperationException` for a missing thread, no agent, or a busy thread, and `KeyNotFoundException` for an unknown agent; the call host then ends the call.

A browser offer can name the thread before it is answered, so a refusal reaches the browser:

```csharp
var answer = await runtime.AnswerWebRtcOfferAsync(
    offer, caller, new ThreadKey(sessionId, threadId), agentId: "support", cancellationToken: ct);
```

It uses the runtime's own WebRTC route (`AddWebRtcCalls`). For a route on a call host you own, pass its endpoint as `endpoint:`.

Refusals are `CallException`s: `NotFound` for a missing session, thread or agent, `InvalidState` for a busy thread. An offer that renegotiates a running call (its `pc_id`, no restart) keeps the call where it is.

### Over HTTP

With `AddVoiceCalls().AddWebRtc(...)`, `MapVoiceCalls` also maps the thread's call route beside its `/inputs` and `/events`:

```http
POST /sessions/{sessionId}/threads/{threadId}/voice?agentId=support
Content-Type: application/json

{ "sdp": "v=0...", "type": "offer" }
```

The body is the WebRTC offer, as `POST /offer` takes it. `agentId` is optional. The session, thread and agent are checked as for `/inputs`. The caller is identified by the WebRTC route's `IdentifyCaller`, as on `/offer`. The answer is the WebRTC answer and the call's ID:

```json
{ "sdp": "v=0...", "type": "answer", "pc_id": "pc_4f1c..." }
```

`PATCH` (candidates) and `DELETE` (hang-up) at the same path act on the call by its `pc_id`, so a realtime client pointed at this path works unchanged. Refusals are `application/problem+json` with a `reason`: `not_found` (404) for a missing session, thread or agent, `invalid_state` (409) for a busy thread, `invalid_request` (400) for a bad body or no agent. Who may call which thread is your authorization: `MapVoiceCalls` returns the conventions of these routes and the signalling routes, such as `RequireAuthorization()`. If the agent API is mapped under a prefix, map the calls in a group with the same prefix.

The route only starts the call. Everything else is the thread's endpoints: observe it with `/events?hierarchy=threadAndDescendants` for the caller's transcript (`USER_AUDIO_TRANSCRIPT_*`), the agent's text and speech (`TEXT_*`, `SPEECH_OUTPUT_*`), the call's events and subagent threads; answer requests with `/responses` on the request's own thread; stop a turn with `/executions/{id}/cancel`.

### In The Browser

`@hpd-research/hpd-agent-client/voice` does this for you. It is a separate entry point, and its WebRTC client, `@hpd/realtime-media-client`, is an optional peer dependency: an app that imports only the main entry point bundles no WebRTC code.

```ts
import { AgentClient } from '@hpd-research/hpd-agent-client';
import { connectVoice } from '@hpd-research/hpd-agent-client/voice';

const client = new AgentClient({ baseUrl });
const voice = await connectVoice(client, { sessionId, threadId, agentId: 'support' });

voice.on('transcript', t => ui.caption(t.text, t.final));   // what the caller said
voice.on('text', d => ui.agentSays(d.messageId, d.text));   // what the agent is saying
voice.on('request', r => ui.showApproval(r));               // answer by click, or by voice on the call
voice.on('state', s => ui.status(s));                       // connecting, listening, thinking, speaking, ended
voice.on('event', e => ui.timeline(e));                     // everything under the thread: tools, subagents, call events

await voice.respond({ type: 'PERMISSION_RESPONSE', requestId, sourceName, choiceId });  // on the request's own thread
await voice.interrupt();                                    // Stop: cancels the thread's active execution
voice.thread;                                               // the thread: history, send, fork
await voice.hangUp();
```

`connectVoice` observes the thread from its current head with `threadAndDescendants`, then opens the call with `RealtimeCall.connect` against the thread's `/voice` path, with the client's headers. It takes the realtime call's options (microphone, playback, ICE servers, reconnect), and `on` handlers attached before the call starts. Requests raised before the call are in `voice.pendingRequests`. A spoken message is reported from its speech as the caller hears it (`spoken: true`); show the latest `text` event per `messageId`.

## Call Middleware

`IVoiceCallMiddleware` adds two hooks to shared middleware. `AddVoice` (and `AddWebRtcCalls` or `AddSipCalls`) adds two shared middleware of its own: `GreetingMiddleware`, which says `Greeting`, and `ReadAloudMiddleware`. Remove or replace them after `AddVoice`, like any shared middleware, with `RemoveMiddleware<GreetingMiddleware>()` or `ReplaceMiddleware<GreetingMiddleware>(...)`.

Register your own with `WithMiddleware`:

```csharp
public sealed class PersonalGreeting(ICustomerLookup customers) : IVoiceCallMiddleware
{
    public async Task OnCallStartedAsync(CallStartedContext context, CancellationToken ct)
    {
        if (context.SinceLastCall < TimeSpan.FromMinutes(2))
            return;   // a dropped call redialled: no second greeting

        var customer = await customers.FindAsync(context.Caller.Id, ct);
        var opener = context.IsFirstCall ? "thanks for calling Acme" : "welcome back";
        await context.SayAsync($"Hi {customer?.FirstName}, {opener}.", ct);
    }

    public Task OnCallEndedAsync(CallEndedContext context, CancellationToken ct) =>
        customers.LogCallEndedAsync(context.Caller.Id, context.Reason, ct);
}

runtimeBuilder.WithMiddleware(new PersonalGreeting(customers));
```

| Context | Members |
| --- | --- |
| `CallStartedContext` | `Channel`, `CallId`, `Caller`, `AgentId`, `Voice` (the answering agent's settings), `Services`, `IsFirstCall`, `SinceLastCall`, `SayAsync` |
| `CallEndedContext` | `Channel`, `CallId`, `Caller`, `AgentId`, `Services`, `Reason` (`HungUp`, `Transferred`, `Shutdown`, `Failed`), `Duration` |

- `OnCallStartedAsync` runs for each call before the caller is heard. On a new channel it runs after `OnChannelOpenedAsync`. `SayAsync` speaks a fixed line and stores it as the agent's message; the caller's first turn waits for it, up to `CallStartedTimeout`.
- `OnCallEndedAsync` runs after the call is gone, once for every call whose start hooks ran. It cannot say anything.
- Start hooks run in the order the middleware were added, end hooks in reverse.
- `IsFirstCall` is true when this call opened the channel. `SinceLastCall` comes from this process's memory: it is null on a first call and after a restart.
- A hook that throws goes to `OnErrorAsync` with `ErrorSource.Channel`, and the call goes on.

## Reply Latency

On a `Chat` agent, the reply is started and spoken as early as it can be:

- **Preemptive replies.** When a final transcript arrives while the caller is quiet, the reply to those words starts at once, before the end of the turn is confirmed. It is held: not spoken, not recorded, no event published, no tool run and no approval asked. More words from the caller withdraw it, and the next final starts another, up to `Turn.Preemptive.MaxAttempts` per turn and only while the caller has spoken at most `MaxSpeechDuration`. Words that end in a hesitation start none. When the turn is sent, it adopts the held reply if its text is the same (case, punctuation and spacing ignored) and the history, instructions and tools are unchanged; what was already generated is spoken at once. Otherwise the held reply is dropped and leaves no trace, though its model call was made and billed. A reply not adopted within `Timeout` is withdrawn. Turn it off with `"preemptive": { "enabled": false }`.
- **Warm connections.** The text-to-speech client's connection is opened when the call starts, and opened again when the caller starts speaking after 45 s without speech. Speech-to-text keeps one connection for the whole call.
- **First piece sooner.** A sentence goes to speech as soon as its end mark arrives; there is no minimum length.
- **Next piece early.** On providers synthesized piece by piece, the next piece is synthesized while the current one plays. Audio stays in order, and a cut cancels both.

`CallTurnLatencyEvent` reports where each turn's time went.

```json
{
  "voice": {
    "turn": { "preemptive": { "enabled": true, "maxAttempts": 3, "maxSpeechDuration": "00:00:10", "timeout": "00:00:05" } },
    "output": { "transcriptTiming": "spoken" }
  }
}
```

## During A Call

Tools and middleware reach the call through the channel's capabilities:

```csharp
if (context.Channel?.GetCapability<ICallControl>() is { } call)
    await call.SendDtmfAsync("1");
```

| Capability | Members |
| --- | --- |
| `ICallControl` | `CallId`, `Route`, `CanTransfer`, `CanBridge`, `IsBridged`, `TransferAsync`, `SendDtmfAsync`, `BridgeAsync`, `HangUpAsync`. |
| `IPlaybackTracker` | `PlayingMessageId`, `TryGetHeard`: what the caller heard of each spoken message. Present once speech output is in place. |

### Transfer

`TransferAsync(target)` hands a SIP call to another number or SIP URI (a blind transfer, SIP REFER). `CanTransfer` is true on a connected SIP call; other calls throw `NotSupportedException`. If the far end refuses or the transfer fails, it throws `CallTransferException` with `Outcome` and `StatusCode`, and the call goes on. When it succeeds the call ends with reason `Transferred`: the agent's reply in history becomes what the caller heard, `CallTransferredEvent` is stored before `CallEndedEvent`, and the call-ended hooks run.

### Bridge

`BridgeAsync(to)` dials another party with the runtime's dialer (`VoiceOptions.Dialer`) and joins the two calls. It returns once the other party answers. `CanBridge` is true on a connected call when a dialer is set up; without one it throws `NotSupportedException`, and a dial that fails throws `CallBridgeException`, after which the agent carries on.

While bridged (`IsBridged`), the agent is held: its speech is cut and its reply in history becomes what the caller heard, the caller is not heard, and replies are not spoken. When the other party hangs up, the agent hears the caller again and answers their next turn. When the caller hangs up, or the call ends, the other party is hung up. The other leg runs no agent.

### Recording

```json
{ "voice": { "recording": { "callAudio": true, "replyAudio": true } } }
```

- `CallAudio` records the call as a stereo 16 kHz WAV, the caller on the left and the agent on the right. It is written to temporary files during the call and stored in the session's content store when the call ends, named `call-{callId}.wav`, with `CallRecordingCapturedEvent`. Nothing is recorded while the call is bridged.
- `ReplyAudio` stores each reply spoken on a call, chat or realtime, when its playback ends, trimmed to what the caller heard, named `reply-{messageId}.wav`, with `SpeechOutputArtifactCapturedEvent`.

Both are artifacts of the conversation's session (tag `kind` = `artifact`), and the events carry the content ID.

## Events

| Event | Stored | When |
| --- | --- | --- |
| `CallStartedEvent` | yes | A call started, on the conversation thread. |
| `CallEndedEvent` | yes | A call ended, with `Reason`, `Duration`, `CallerTurns`, `AgentTurns`, `Interruptions` and `Agents`. |
| `CallFailedEvent` | yes | The call could not be set up or failed and was hung up. `Error` (`ProviderErrorInfo`) says why: a client's setup diagnostic, or the provider's error with its code, message, category, HTTP status and request id. `Family` names the client that did not resolve. |
| `CallTurnLatencyEvent` | no | One per caller turn sent: the times from the end of the caller's speech to each transcript commit, the end of turn, the reply's start, its first text, first piece and first audio, and what became of its preemptive replies (`Preemptive`: `none`, `adopted`, `discarded`, `withdrawn` or `failed`). |
| `CallTransferredEvent` | yes | The call was transferred to `Target`. |
| `CallBridgedEvent`, `CallBridgeEndedEvent` | yes | The call was bridged to `To`, and the bridge ended, with `EndedBy` (`bridged-party`, `caller` or `call-ended`) and `Duration`. |
| `CallRecordingCapturedEvent` | yes | The call's audio was stored, with `ContentId`, `MediaType`, `Duration` and `Channels`. |
| `CallerSpeechStartedEvent`, `CallerSpeechEndedEvent` | no | The caller started or stopped speaking. |
| `SpeechOutputStartedEvent`, `...ProgressEvent`, `...CompletedEvent`, `...InterruptedEvent` | no | Playback of a spoken message. |
| `SpeechOutputFailedEvent` | no | A message could not be spoken. `Error` (`ProviderErrorInfo`) is the text-to-speech provider's error as its error handler classified it, for example ElevenLabs' `paid_plan_required` (HTTP 402) when a free plan uses a library voice; or a framework code (`tts.not_configured`, `tts.no_audio`, `tts.format_unplayable`, `tts.synthesis_failed`, `speech.playback_failed`). |
| `SpeechOutputProgressEvent` | no | The agent's live transcript: `Text` is the message's text so far, from its start; show the latest. With `TranscriptTiming` `Spoken` it grows as the audio plays and ends with the whole message before `...CompletedEvent`; a cut message ends with `SpeechOutputInterruptedEvent.HeardText`. With `Generated` it follows the model's text. History keeps the text generated, or, when cut, what the caller heard. |
| `SpeechOutputPausedEvent`, `SpeechOutputResumedEvent` | no | Playback paused when the caller spoke over the agent, and resumed after a false interruption (`BargeIn.ResumeAfterFalseInterruption`). |
| `SpeechOutputArtifactCapturedEvent` | yes | The audio of a spoken message was kept, such as a read-aloud reply or, with `ReplyAudio`, a reply on a call. |

Call events are in the `call` family and speech output events in the `speech-output` family. The caller's transcripts use the core `UserAudioTranscript*` events, under the id of the user message the turn becomes: each `UserAudioTranscriptDeltaEvent` carries the turn's text so far (show the latest), then `UserAudioTranscriptCompletedEvent` the whole text.
