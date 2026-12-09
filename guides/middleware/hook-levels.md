# Hook Levels

Middleware hooks fire at different levels: the runtime, a channel, an input, a message turn, an iteration, a function, and, with `HPD-Agent.Voice`, a call. This page shows where each one fires. For what each context carries, see [Hook Fields](hook-fields.md); for order and registration, see [Middleware Lifecycle](../../concepts/middleware-lifecycle.md).

| Level | Hooks | Fires | Who gets it |
| --- | --- | --- | --- |
| Runtime | `BeforeStartAsync`, `AfterStartedAsync`, `BeforeStopAsync`, `AfterStoppedAsync` | Once per runtime for shared middleware; once per agent for middleware the agent's definition declares | All middleware |
| Channel | `OnChannelOpenedAsync` | Once per channel key, when its record is first stored, before any input | Shared middleware only |
| Call | `OnCallStartedAsync`, `OnCallEndedAsync` (`IVoiceCallMiddleware`) | Once per call | Shared middleware that implements `IVoiceCallMiddleware` |
| Input | `BeforeInputAsync`, `AfterInputAsync` | Once per input, including control inputs that start no turn | The answering agent's pipeline |
| Message turn | `BeforeMessageTurnAsync`, `AfterMessageTurnAsync` | Once per user message turn | The answering agent's pipeline |
| Iteration | `BeforeIterationAsync`, `WrapModelTurnStreamingAsync`, `BeforeToolExecutionAsync`, `AfterIterationAsync` | Once per model call in the turn | The answering agent's pipeline |
| Function | `BeforeParallelBatchAsync`, `BeforeFunctionAsync`, `WrapFunctionCallAsync`, `AfterFunctionAsync` | Per batch and per tool call | The answering agent's pipeline |
| Thread | `BeforeThreadForkCommitAsync` | When a fork is committed | The agent's pipeline |
| Error | `OnErrorAsync` | Once per terminal failure | All middleware |

## Where Each Hook Fires

A caller phones in twice; the runtime answers with `AddVoice`. Hooks marked `(voice)` come from `IVoiceCallMiddleware`.

```text
AgentRuntime
│
├─ BuildAsync
│    shared middleware ......... BeforeStartAsync → AfterStartedAsync      (once per runtime)
│    definition middleware ..... BeforeStartAsync → AfterStartedAsync      (when the agent is built)
│
├─ CHANNEL ("call", "+15551234567")
│   │  first open → key stored with its session
│   ├─ OnChannelOpenedAsync ............................... once per key, before any input
│   │
│   ├─ CALL 1
│   │   ├─ OnCallStartedAsync (voice) ..................... IsFirstCall = true
│   │   │      └─ GreetingMiddleware → SayAsync(...)
│   │   ├─ INPUT: say (control input, no model call)
│   │   │     BeforeInputAsync → AfterInputAsync .......... no turn hooks
│   │   ├─ INPUT: caller speech (after the end of their turn)
│   │   │     BeforeInputAsync
│   │   │       BeforeMessageTurnAsync
│   │   │         ┌ BeforeIterationAsync
│   │   │         │   WrapModelTurnStreamingAsync
│   │   │         │   BeforeToolExecutionAsync
│   │   │         │     BeforeParallelBatchAsync
│   │   │         │     BeforeFunctionAsync → WrapFunctionCallAsync → AfterFunctionAsync
│   │   │         └ AfterIterationAsync
│   │   │       AfterMessageTurnAsync
│   │   │     AfterInputAsync
│   │   ├─ caller hangs up
│   │   └─ OnCallEndedAsync (voice) ....................... Reason = HungUp
│   │
│   ├─ CALL 2  (same caller, later)
│   │   ├─ OnCallStartedAsync (voice) ..................... IsFirstCall = false, SinceLastCall set
│   │   └─ OnCallEndedAsync (voice)
│   │
│   └─ CloseAsync ......................................... no hook
│
├─ any failure ............................................ OnErrorAsync (ErrorSource.Channel for the channel and call hooks)
│
└─ dispose: calls end (Reason = Shutdown), then BeforeStopAsync → AfterStoppedAsync
```

A chat channel, such as a Slack bot, has the same shape without the call level: `OnChannelOpenedAsync` once, then input and turn hooks for each message.

When a channel's `Route` sends an input to another agent, that agent runs its own input and turn hooks on the same thread. No channel or call hook fires for the change.

## Rules

- **Channel and call hooks belong to shared middleware.** No agent has been chosen when a channel opens, so `OnChannelOpenedAsync` runs only on middleware added with `AgentRuntimeBuilder.WithMiddleware`. Voice finds the shared middleware that implement `IVoiceCallMiddleware`.
- **Opened fires once per key.** Not again when the key reopens, resumes or the runtime restarts. With `Persist = false`, closing removes the key, so the next open fires it again.
- **Input waits for them, briefly.** Input sent while `OnChannelOpenedAsync` runs waits up to `WithChannelOpenedTimeout` (5 seconds by default). Caller speech waits for `OnCallStartedAsync` up to `VoiceOptions.CallStartedTimeout` (5 seconds by default). After that the input proceeds while the hook keeps running.
- **Their failures do not block the conversation.** An exception in a channel or call hook goes to `OnErrorAsync` with `ErrorSource.Channel`, and the channel or call goes on.
- **Start hooks run in registration order, end hooks in reverse.** This holds for `OnCallStartedAsync` and `OnCallEndedAsync` as for the other `Before*` and `After*` hooks.

## The Channel In Hooks

Input, turn, iteration, function and error hooks can read the conversation they serve through `context.Channel` (`IChannelContext`): its `Key`, `Scope`, the `Sender` of the input, and capabilities such as voice's call control. Tools read the same value through `FunctionExecutionContext.Channel`. It is null for runs started without a channel, so middleware written for channels should do nothing without one. Runtime hooks have no channel: they are not tied to one conversation.

See [Use The Channel In Tools And Middleware](../channels/overview.md#use-the-channel-in-tools-and-middleware) and [Voice Calls](../audio/voice-calls.md).
