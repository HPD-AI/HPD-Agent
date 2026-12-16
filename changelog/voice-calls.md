# Voice calls (in progress)

This pre-1.0 change adds `HPD-Agent.Voice` and `HPD-Agent.Voice.AspNetCore`, which answer phone and browser calls with a runtime's agents. They ship beside `HPD-Agent.Audio`, which is unchanged; the new packages take its name when it is removed. See [Voice Calls](../guides/audio/voice-calls.md).

A call is heard and answered. The caller's speech becomes the agent's turns, and its replies are spoken back. The caller can talk over the agent, the agent greets callers and asks for approvals aloud, and a call can be transferred, bridged to another party and recorded.

```csharp
var support = new AgentConfig { Name = "support" }
    .WithOpenAI("gpt-5-mini")
    .WithOpenAISpeechToText("gpt-transcribe")
    .WithElevenLabsTextToSpeech()
    .WithVoice(v => v with { Greeting = "Hi, this is Acme support." });

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("support", support, isDefault: true)
    .AddVoice()
    .AddSipCalls(sipOptions)
    .BuildAsync();
```

Other changes made for calls have entries of their own: [Agent client access](agent-client-access.md), [Streaming transcript commits](streaming-transcript-commits.md), [Silero and Smart Turn providers](silero-and-smart-turn-providers.md), [Realtime call audio](realtime-call-audio.md) and [Outbound audio pause](outbound-audio-pause.md).

## How a call runs

Each call gets the answering agent's clients once, with `AcquireClientsAsync`, and releases them when the call's channel closes.

On a `Chat` agent:

1. The caller's audio is read once, as 16 kHz mono, and goes to voice activity detection, end-of-turn detection and speech-to-text.
2. Voice activity and end of turn use the agent's `Clients.VoiceActivity` and `Clients.EndOfTurn` when set, else Silero and Smart Turn with their shipped models, loaded once per process.
3. At each end of speech, the caller's speech is committed to the speech-to-text provider. When the turn ends, it waits up to `Turn.TranscriptWait` for that commit's final transcript, then sends what it has. A final that arrives after its turn was sent is dropped.
4. The turn is sent to the caller's channel. The reply is cut into pieces (`Output`), spoken with the agent's text-to-speech client, and played as it is synthesized.
5. Without a speech-to-text client the call stays up but is not heard, and `UserAudioTranscriptFailedEvent` reports `stt.not_configured`.

On a `Realtime` agent, the call streams the caller's audio into one realtime session for the whole call and plays the model's audio. No speech-to-text or text-to-speech client is used for the model's turns. See [Realtime call audio](realtime-call-audio.md).

The transport is chosen as for runs: see [The model transport is explicit](model-transport-is-explicit.md).

## Barge-in and heard text

When the caller speaks over the agent for at least `BargeIn.MinSpeech`, the agent's speech pauses. With `BargeIn.ResumeAfterFalseInterruption` (the default):

- If the caller's turn has at least `BargeIn.MinWords` words and is not a backchannel ("mm-hm"), the speech is cut, the running turn is interrupted, the reply in history becomes what the caller heard, and the caller's turn is sent.
- If no turn comes and the caller is quiet for `BargeIn.FalseInterruptionTimeout` (2 s), the speech resumes where it paused.

With it off, barge-in cuts the speech at once. On a realtime agent the caller's words are not known, so any turn counts as an interruption.

What the caller heard comes from the text-to-speech provider's word timings when it gives them, else from a speaking-rate estimate. `IPlaybackTracker` on the call's channel reports it. If the call ends while the agent is speaking or paused, history keeps what the caller heard.

## Greeting, approvals and read-aloud

- `Greeting` is said when a call starts, with no model call, and stored as the agent's message. A call that starts within `GreetingRedialWindow` (2 min) of the caller's last call is not greeted again. If the caller talks over it, the stored message becomes what they heard. `GreetingMiddleware` says it; remove or replace it like any shared middleware.
- A permission request during a call is asked aloud. The caller answers by saying yes, no or a choice's name, or on a phone line by keypad (`Approvals`). An unclear answer is asked once more; a second, or `ApprovalTimeout` (15 s) of silence, denies it. An answer from elsewhere, such as a dashboard, wins.
- `ReadAloud` speaks the final reply of runs that are not calls (`Always` or `WhenInputWasAudio`). `ReadAloudMiddleware` stores the audio in the session's content store and announces it with the stored `SpeechOutputArtifactCapturedEvent`. The message keeps only its text.

`AddVoice`, `AddWebRtcCalls` and `AddSipCalls` register `GreetingMiddleware` and `ReadAloudMiddleware` once, as shared middleware.

## One agent per call

The agent that answers a call is fixed for the whole call. `VoiceOptions.Route` runs once when the call opens, with no input; every later turn of the call goes to the same agent, with the same clients and settings. To reach another agent or a person, transfer or bridge the call. A call bound to a workflow is not heard or spoken; bind calls to an agent.

## Transfer, bridge and recording

| Feature | Behaviour |
| --- | --- |
| Transfer | `ICallControl.TransferAsync` does a SIP blind transfer (REFER). `CanTransfer` is true on a connected SIP call; other calls throw `NotSupportedException`. A refused transfer throws `CallTransferException` (`Outcome`, `StatusCode`) and the call goes on. A transfer that succeeds ends the call with `CallEndReason.Transferred`. |
| Bridge | `ICallControl.BridgeAsync` dials another party with `VoiceOptions.Dialer` and joins the two calls. The agent is held while bridged (`IsBridged`): it is not heard and does not speak. When the other party leaves, the agent carries on; when the caller leaves, the other party is hung up. A failed dial throws `CallBridgeException`. |
| Recording | `Recording.CallAudio` stores the call as a stereo 16 kHz WAV, caller left and agent right, when the call ends. `Recording.ReplyAudio` stores each spoken reply, trimmed to what played. Both go to the session's content store. |

## Added

| Area | Added |
| --- | --- |
| Agent settings | `AgentConfig.Voice` (`VoiceConfig`) and `WithVoice`; `AgentRunConfig.Voice` overrides it for one run (`VoiceRunConfig` here, renamed `VoiceConfigOverrides` in [One Definition Per Setting](one-definition-per-setting.md)). JSON section `voice`, with enum names and unknown fields refused. Hosted `PATCH /agents/{agentId}` takes `voice`, and `clear` accepts `"voice"`. |
| `VoiceConfig` | `Enabled`, `Greeting`, `GreetingRedialWindow`, `Approvals` (`VoiceApprovals`), `ApprovalTimeout`, `ReadAloud` (`ReadAloudMode`), `BargeIn` (`VoiceBargeInConfig`), `Turn` (`VoiceTurnConfig`), `Output` (`VoiceOutputConfig`), `Recording` (`VoiceRecordingConfig`). |
| Barge-in | `VoiceBargeInConfig`: `Enabled`, `MinSpeech`, `MinWords`, `ResumeAfterFalseInterruption`, `FalseInterruptionTimeout`. |
| End of turn | `VoiceTurnConfig`: `CompleteSilence`, `IncompleteSilence`, `CompleteThreshold`, `TranscriptWait`, `Commits` (`VoiceTranscriptCommits`), `CommitTimeout`, `IgnoreBackchannels`, `Preemptive` (`VoicePreemptiveConfig`: `Enabled`, `MaxAttempts`, `MaxSpeechDuration`, `Timeout`). |
| Output | `VoiceOutputConfig`: `Chunking` (`VoiceTextChunking`), `MaxChunkCharacters`, `StripMarkdown`, `TranscriptTiming` (`VoiceTranscriptTiming`: `Spoken` or `Generated`). |
| Recording | `VoiceRecordingConfig`: `CallAudio`, `ReplyAudio`. |
| Runtime | `AddVoice(Action<VoiceOptions>)`: one channel per caller, keyed `("call", caller)`, on the default agent, `WhenBusy = Interrupt`. `VoiceOptions.Binding`, `Route`, `Session`, `WhenBusy`, `Persist`, `CallStartedTimeout`, `Host`, `Dialer`. `AddWebRtcCalls`, `AddSipCalls`, `runtime.WebRtcCalls`, `AnswerCallAsync`, `DialAsync`. |
| ASP.NET | `AddVoiceCalls` (the application's single call host, answered by the hosted runtime) and `MapVoiceCalls`. |
| Middleware | `IVoiceCallMiddleware` with `OnCallStartedAsync` and `OnCallEndedAsync`. `CallStartedContext` (`CallId`, `AgentId`, `Voice`, `Channel`, `Caller`, `Services`, `IsFirstCall`, `SinceLastCall`, `SayAsync`), `CallEndedContext` (`CallId`, `AgentId`, `Channel`, `Caller`, `Services`, `Reason`, `Duration`), `CallEndReason`. `GreetingMiddleware`, `ReadAloudMiddleware`. |
| Channels | `AgentChannel.PrepareReplyAsync`, `ChannelReplyPreparation` and `ChannelReplyPreparationOutcome`: a reply started before its input is sent, held unrecorded, and adopted by the input's turn when the request matches. |
| Speech providers | `ISpeechConnectionWarmup`, returned by a text-to-speech client's `GetService` to open its connection ahead of the first request. The OpenAI and ElevenLabs clients implement it. |
| Capabilities | `ICallControl` (`CallId`, `Route`, `CanTransfer`, `CanBridge`, `IsBridged`, `TransferAsync`, `SendDtmfAsync`, `BridgeAsync`, `HangUpAsync`), `CallTransferException`, `CallBridgeException`. `IPlaybackTracker` (`PlayingMessageId`, `TryGetHeard`) and `HeardText`. |
| Stored events | `CallStartedEvent`, `CallEndedEvent` (with `CallerTurns`, `AgentTurns`, `Interruptions`), `CallFailedEvent` (`Error`, `Family`), `CallTransferredEvent`, `CallBridgedEvent`, `CallBridgeEndedEvent`, `CallRecordingCapturedEvent`, `SpeechOutputArtifactCapturedEvent`. |
| Live events | `CallerSpeechStartedEvent`, `CallerSpeechEndedEvent`, `CallTurnLatencyEvent`; `SpeechOutputStartedEvent`, `SpeechOutputProgressEvent` (`Text`: the message's text spoken so far), `SpeechOutputPausedEvent`, `SpeechOutputResumedEvent`, `SpeechOutputCompletedEvent`, `SpeechOutputInterruptedEvent`, `SpeechOutputFailedEvent`. |
| Feature context | `SharedMiddleware`, `ReportErrorAsync`, `WaitForChannelOpenedAsync`, `ResolveTransport`, `AcquireClientsAsync` and `ContentStore`, for packages that run their own calls and hooks. |
| Provider contracts | The streaming speech-to-text and push text-to-speech contracts, in `HPD.Agent.Voice.Providers`. See [Streaming transcript commits](streaming-transcript-commits.md). |

Call events are in the `call` family and speech output events in the `speech-output` family. The caller's transcripts use the core `UserAudioTranscript*` events.

## Reply latency

- **Preemptive replies.** On a `Chat` agent, a final transcript that arrives while the caller is quiet starts the reply before the end of the turn is confirmed. The reply is held: it is not spoken or recorded, publishes no event, runs no tool and asks no approval. More words withdraw it and the next final starts another (`Turn.Preemptive.MaxAttempts`, 3). None starts once the caller has spoken longer than `MaxSpeechDuration` (10 s), or for words that end in a hesitation. The sent turn adopts it when its text matches (case, punctuation and spacing ignored) and the history, instructions and tools are unchanged; text already generated is spoken at once. Otherwise it is dropped without a trace, though its model call was made. A held reply not taken within `Timeout` (5 s) is withdrawn. On by default.
- **Text follows audio.** `SpeechOutputProgressEvent.Text` is the text spoken so far, paced by the provider's word timings or the speaking-rate estimate, and replaces `HeardTextLength`. Set `Output.TranscriptTiming` to `Generated` to release it as the model writes it instead. History keeps the generated text, or what the caller heard when the reply was cut.
- **Warm connections.** The text-to-speech connection opens when the call starts, and again when the caller speaks after 45 s without speech.
- **First piece sooner.** A sentence goes to speech at its end mark. `FirstChunkMinCharacters` is removed.
- **Next piece early.** Providers synthesized piece by piece synthesize the next piece while the current one plays. Audio stays in order, and a cut cancels both.
- `CallTurnLatencyEvent` (live) reports, per caller turn, the times from the end of speech to each transcript commit, the end of turn, the reply's start, its first text, first piece and first audio, and what became of its preemptive replies.

## Fixes from the first real call

- The turn waited for the first interim transcript only up to `TranscriptWait`, then sent it ("Hey") and dropped the final ("Hey, how's it going?"). An interim that arrives after the wait ran out now waits for its final, up to another `TranscriptWait`.
- A turn of two utterances is one transcript line, under the user message's id.
- A turn that ends in a hesitation ("Yeah, um") waits twice `IncompleteSilence`. A turn of nothing but hesitation ("Um,") is not sent.
- A superseded turn's speech is cut (`IOutboundSpeech.CutTurnAsync`): its queued messages are dropped, and the one playing is cut where the caller stopped hearing it.
- A call that cannot be set up, such as one whose text-to-speech credentials are refused, is hung up with `CallFailedEvent` on the conversation thread.
- OpenAI text-to-speech streams: playback starts at the first bytes of `/v1/audio/speech`, for every speech model.
- OpenAI streaming speech-to-text opens its session with `intent=transcription`. `?model=` opened a conversation session, which refuses transcription models.
- Speech failures say why. `SpeechOutputFailedEvent` and `CallFailedEvent` carry `Error` (`ProviderErrorInfo`, as chat errors and `UserAudioTranscriptFailedEvent` do) in place of a string: the text-to-speech provider's error as its error handler classified it (code, message, category, HTTP status, request id), or a framework code. Both implement `IErrorEvent`. Before, every synthesis failure read "Synthesizing the speech failed." and the provider's reason, such as ElevenLabs refusing a library voice on a free plan, was only in the server log. **Breaking:** `SpeechOutputFailedEvent.ErrorMessage` and `CallFailedEvent.ErrorCode`/`ErrorMessage` are now read from `Error`.
- On net10.0, `HPD-Agent` references `System.Text.Json` 11.0.1. The net10.0 source generator dropped the defaults of a record section the JSON left partly out, such as `voice.turn`.

## Call policies

- A caller has one live call at a time; a second call from the same caller while the first is live is hung up.
- A call whose party has no identity gets a channel of its own.
- `Voice.Enabled = false` hangs up.
- Hanging up cancels the call's running turns at once.
- Calls take no run config, so `AgentRunConfig.Voice` does not apply to calls yet.

## Not done yet

- On a realtime agent, barge-in cuts only what is played and kept in history: the provider keeps generating and keeps its full reply. See [Realtime call audio](realtime-call-audio.md).
- Replies made while a call is bridged are kept as text but not spoken, and permission requests during a bridge are not asked aloud.
- The approval prompts are fixed English.

The generated TypeScript `AgentConfig` and `AgentRunConfig` gain `voice`.
