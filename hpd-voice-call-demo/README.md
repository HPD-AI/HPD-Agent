# HPD Voice Call Demo

A browser call to an HPD agent, for trying `HPD-Agent.Voice` by hand: talk to an agent from Chrome, interrupt it,
approve a tool by voice, and watch the transcript and the call's events live. It uses only the public API in
[Voice Calls](../guides/audio/voice-calls.md).

It is a .NET 11 ASP.NET app that references the framework projects in `../vendor/HPD-AI-Framework`. It is not packed
and not part of CI.

## Prerequisites

- The .NET 11 SDK.
- Chrome on the same machine. On macOS, allow incoming connections if the firewall asks.
- libopus, staged already at
  `vendor/HPD-AI-Framework/dotnet/shared/src/HPD-RealtimeMedia/src/HPD-Audio.Codecs.Opus.Native/obj/OpusPack`
  (the build copies it next to the app).
- API keys: copy `.env.example` to `.env` and fill in your keys. `.env` is git-ignored. A variable already set in your
  environment wins over the file. At startup the app says which keys it found and where (never their values).

| Variable | Used by |
| --- | --- |
| `OPENAI_API_KEY` | the chat model (`gpt-5-mini`), OpenAI speech to text and text to speech, the realtime model, and the code-built override voice |
| `ELEVENLABS_API_KEY` | ElevenLabs speech to text and text to speech |

The agents reference them as secrets (`openai:ApiKey`, `elevenlabs:ApiKey`), never as literal keys. Without a key the
app still starts and serves the page; a call to an agent that needs it fails, and the events log says why.

## Run

```bash
cd hpd-voice-call-demo
dotnet run                          # ASP.NET hosting (default)
```

Open `http://localhost:5230/`, pick an agent, click **Call**. Wear headphones.

The hosting style is fixed at startup:

| Command | Hosting |
| --- | --- |
| `dotnet run` | `AddVoiceCalls().AddWebRtc()` and `MapVoiceCalls()`: the ASP.NET call host |
| `dotnet run -- --hosting runtime` | `AddVoice()` and `AddWebRtcCalls(...)` on the runtime; the app's `/offer` passes signalling to `runtime.WebRtcCalls` |
| `dotnet run -- --hosting own` | the app's own `AudioCallHost` whose handler is `runtime.AnswerCallAsync`, and its own `WebRtcAudioCallEndpoint` |

## Choosing The Agent

An agent is fixed for a whole call, so every choice on the page is its own registered agent, and the call's
`VoiceOptions.Route` picks it when the call opens. The choice travels in the caller's identity
(`{agent}~{browser}`), so each agent has its own conversation per browser.

- **Transport**: chat (a chat model with speech to text and text to speech) or realtime (OpenAI `gpt-realtime`).
- **Chat providers**: speech to text and text to speech, each OpenAI or ElevenLabs, so four combinations.
- **Definition source**:

| Source | How the agent is set up |
| --- | --- |
| JSON file only | `agents/{combo}.json`, read with `HpdAgentConfigSerializer.ReadFileWithSource(path, providers)`. Edit these files to try other models or voices; restart to apply. |
| C# fluent only | `new AgentConfig { ... }.WithOpenAI(...).WithOpenAISpeechToText(...).WithVoice(...).WithTransport(...)` in `Agents.cs` |
| JSON + code override (Borrowed) | the JSON file, plus a text-to-speech client built in code (OpenAI voice `alloy`), `ClientOverride.Borrow`: one client the app owns, shared by these agents |
| JSON + code override (Transferred) | the same, with `ClientOverride.Transfer`: each agent's runtime owns its client |
| Transport from the runtime default | realtime only: the agent sets no transport; `WithDefaultTransport(Realtime)` supplies it |

Models: chat `gpt-5-mini`; OpenAI speech to text `gpt-live-transcribe`, text to speech `tts-1` voice `nova`;
ElevenLabs speech to text `scribe_v2_realtime`, text to speech `eleven_turbo_v2_5` voice Rachel; realtime
`gpt-realtime` (its greeting is spoken with `tts-1`).

Every agent greets (the greeting names the agent's setup), has barge-in on with the defaults (pause, then resume after a
false interruption), records the call (`Recording.CallAudio`), and has one tool, `book_appointment`, that needs
approval.

## What To Try

For each combination and source:

| Try | Expect in the events log |
| --- | --- |
| Call, and listen | `call started` with the agent, source, hosting and overrides; the greeting in the transcript; `agent speaking` |
| Talk | your words as caller text (grey while interim), the agent's reply streaming |
| Interrupt mid-sentence ("wait, stop") | `barge-in: agent paused`, then `agent cut ... caller heard "..."` and `agent message stored as heard` |
| Say "uh-huh" or cough while it talks | `barge-in: agent paused`, then `false interruption: agent resumed` (chat transport; on realtime any turn interrupts) |
| "Book me for Tuesday at 3 pm" | `tool call: book_appointment`, `approval asked`, the spoken prompt; say "yes" or "no"; `approval resolved` |
| Stay silent at the approval prompt | denied after 15 seconds |
| Hang up while it is replying | `call ended` with totals; the reply stored as heard |
| Hang up and call again within 2 minutes | no second greeting |
| Mixed sources | the replies are in the `alloy` voice whatever the TTS choice; call a Transferred agent several times in a row |
| Read-aloud box (chat agents) | a text run with the run config `Voice.ReadAloud = Always`; `spoken reply ... stored` |

Which overrides are active is shown on the page and logged at each call start. Only agent-level client overrides apply
to a call: there is no public runtime-wide client override, and calls take no run config, so the run-config override
shows only on the read-aloud run.

## Scripted Calls

`wwwroot/test-audio/` holds a kit for driving calls from a script (for example from Claude's browser) instead of
speaking: a fake microphone and recorded caller lines. The page never loads it; a test injects it.

| Clip | Caller says |
| --- | --- |
| `a` | asks to book an appointment for Tuesday at three |
| `b` | "Yes, my name is Ada Lovelace" (approves a booking) |
| `n` | "No, don't book it" (denies a booking) |
| `c` | "Thanks, that's all" |
| `d` | asks for the opening hours on Saturday |
| `e` | asks whether walk-in patients are taken |

Inject the script with a `<script>` tag, so it runs in the page and replaces `getUserMedia` before you click **Call**:

```js
const s = document.createElement('script');
s.src = '/test-audio/harness.js';
document.head.appendChild(s);
```

The microphone then plays a quiet noise bed (so Chrome keeps sending audio) and the clips on command. Send commands by
setting `data-cmd` on the hidden `<pre id="t-out">`, which works from an isolated script world too:

| Command | Does |
| --- | --- |
| `say:a` (any clip) | plays that clip into the call |
| `reset` | clears the collected stats |
| `dump` | writes per-second concealment (`data-rows`) and received-packet and jitter (`data-speech`) figures to `#t-out` |

`#t-out` also holds a summary of the WebRTC receive stats, updated every second (received audio, concealment, packet
loss, jitter buffer). Read the results from the page's transcript and events log. Typical checks: say `a`, then `b` or
`n` when the approval is asked; hang up and call again to test a call that continues the conversation.

## Where The Results Are

- The page: the transcript and the events log. The console prints the same lines.
- `App_Data/sessions`: the conversations (one session per agent and browser).
- `App_Data/content`: the session content store, where `call-{callId}.wav` recordings are stored
  (`CallRecordingCapturedEvent`). The log names the session and content id, and a copy is written to
  `recordings/call-{callId}.wav` (stereo: you on the left, the agent on the right).
- Delete `App_Data` to start fresh (first-call greetings again).
