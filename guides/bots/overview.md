# Bots Overview

HPD bot adapters connect platform conversations to the hosted HPD runtime through [runtime channels](../channels/overview.md). Use the bot packages when you want Slack, Discord, Telegram, WhatsApp, or Teams to drive the same runtime that your HTTP and UI surfaces use.

Start with [Platform Setup](platform-setup.md) when you are wiring a real bot. Use this page to understand what every adapter does with a platform conversation.

Provider pages:

- [Slack Bots](slack.md)
- [Discord Bots](discord.md)
- [Telegram Bots](telegram.md)
- [WhatsApp Bots](whatsapp.md)
- [Teams Bots](teams.md)

## Runtime Flow

```text
platform event, update, interaction, or activity
  -> acknowledged at once (the platform's deadline, such as Slack's 3 seconds)
  -> ChannelKey for the conversation, ChannelInput with a ClientInputId from the platform's message ID
  -> BotChannels.SendAsync: opens the conversation's channel and sends the input
  -> admission: started, joined into the running turn, queued, or refused
  -> one long-lived reader per conversation over the channel's output
  -> the adapter's IBotChannelRenderer: placeholder, streamed text, cards, requests, end of turn
```

The adapter owns the platform: transport, signature checks, payload parsing, keys and platform messages. The runtime owns the conversation: which session it lives in, who answers, turns, requests, tools and middleware. `BotChannels` in `HPD-Agent.Bots.Abstractions` is the shared part in between, the same for every platform.

Adapters use the hosted runtime registered with `AddHPDAgentRuntime(...)`. They resolve the unkeyed `HPDAgentHost` from dependency injection and use its `AgentRuntime` for every conversation, so bot traffic shares stores, middleware, and agent definitions with your other surfaces. See [The Runtime And Its Agents](../../concepts/runtime-and-agents.md).

The adapter core is transport-neutral: generated adapters implement `IBotAdapter.HandleAsync(BotInboundEnvelope, ...)`, and the ASP.NET route is a generated bridge. Polling, socket, worker, or custom hosts dispatch the same adapter.

## Conversations

Each platform conversation is one channel, found by its `ChannelKey`: a kind, such as `slack`, and the platform's own value, such as a team, channel and thread timestamp. The runtime maps the key to the session the conversation lives in, so it continues there on every message and after a restart. The mapping is in the runtime's channel store; configure a durable one with `WithChannelStore(...)` so conversations survive a restart (see [Keep Conversations Across Restarts](../channels/overview.md#keep-conversations-across-restarts)).

Every input carries a `ClientInputId` made from the platform's message ID, such as `slack:{channel}:{ts}`. A platform that delivers one message twice, or as two events, gets it admitted once: the second send returns `AgentAdmission.Duplicate`.

| Platform | Conversation key | `ClientInputId` |
| --- | --- | --- |
| Slack | `slack` / `{team}:{channel}:{thread_ts}` | `slack:{channel}:{ts}`, or `slack:cmd:{trigger_id}` for a slash command |
| Discord | `discord` / `{guild}:{channel}:{thread}` | `discord:{message id}`, or `discord:i:{interaction id}` for a slash command |
| Telegram | `telegram` / `{chat}:{topic}` | `telegram:{chat}:{message_id}` |
| WhatsApp | `whatsapp` / `{phone_number_id}:{wa_id}` | `whatsapp:{wamid}` |
| Teams | `teams` / `{conversation id}` | `teams:{conversation id}:{activity id}` |

## Who Answers

Every bot config derives from `BotChannelConfig`:

| Setting | Meaning |
| --- | --- |
| `Binding` | Who answers, such as `new ChannelBinding.Agent("support")` or a workflow binding. |
| `Route` | A function that picks the binding per conversation, called on every send. Use it instead of `Binding` to route by lookup. |
| `Session` | Chooses the session a conversation's first message opens, such as a user's earlier session. |
| `WhenBusy` | What a message does while a turn runs. Null uses the agent's own setting, which is `Join` by default. |
| `IdleTimeout` | A conversation with nothing running closes its channel after this long (15 minutes) and reopens on its next message. |

With neither `Binding` nor `Route`, the runtime's default agent answers on the conversation session's first thread. These map onto `ChannelOptions`; see [Choose Who Answers](../channels/overview.md#choose-who-answers).

## Messages While A Turn Runs

A turn replies to the first message it answers. With the default `WhenBusy = Join`, a message sent while a turn runs joins that turn: the agent reads it before its next model request, and the message gets an acknowledgement instead of a reply of its own. With `Queue` it waits and is answered by the next turn. With `Reject` its sender is told the agent is busy.

| Platform | A joined or queued message gets |
| --- | --- |
| Slack | An :eyes: reaction when joined, :hourglass_flowing_sand: when queued. |
| Discord, Telegram, WhatsApp | A 👀 reaction; a Discord slash command gets a short reply instead, since every interaction must be answered. |
| Teams | Nothing: a joined message is answered by the running turn's stream. |

Each adapter passes a reply target with each message: where a turn that message starts should reply, such as an interaction token. `BotChannels` keeps a bounded map from `ClientInputId` to reply target, and a turn uses the target of the first input in its `TurnStarted.Inputs`.

## Streaming

A turn posts a placeholder, then shows its text as it streams. Edits are throttled, not debounced: the first piece of text is shown at once, then at most one edit per interval while text keeps coming, and the final text when the message completes.

| Platform | Edit interval |
| --- | --- |
| Slack, Telegram | 500 ms |
| Discord | 1000 ms |
| WhatsApp | None: no placeholder, and each message is sent once, complete |
| Teams | Every piece of text, appended to Teams' native stream; with no open Teams turn, each message once, complete, posted proactively |

The interval comes from the adapter's `[HpdStreaming]` attribute and is registered as the named `BotStreamingOptions` for the platform. Change it with `services.Configure<BotStreamingOptions>("slack", o => o.EditInterval = TimeSpan.FromSeconds(1))`; a null interval shows each message once, complete.

Every platform has a stop control, which calls `BotChannels.InterruptAsync` for the running turn; the turn ends as cancelled and says `(stopped)`. Your own code can call `InterruptAsync` too.

| Platform | Stop control |
| --- | --- |
| Slack | A Stop button on the placeholder. |
| Discord | A Stop button on the placeholder, and the `/stop` slash command. |
| Telegram | The `/stop` command. |
| WhatsApp | The message `stop`. |
| Teams | `/stop`. |

A stop command is not sent to the agent.

## Requests And Cards

Every request a conversation raises is shown from its `ChannelRequestPrompt`: tool permissions, questions, a subagent's questions and client-tool calls, and requests of other packages that register a prompter. A choice the user picks is answered with `BotChannels.RespondAsync`, answers to questions with `BotChannels.AnswerAsync`, and the runtime records who answered. A request that cannot be answered from the platform, or that no prompter knows, is shown without answer controls. When a request closes, answered here or elsewhere, expired or cancelled, its message says so. See [Channel Output And Requests](../channels/output-and-requests.md#answer-a-request).

| Platform | Answer controls |
| --- | --- |
| Slack | Buttons per choice, and a form for questions. |
| Discord | Buttons per choice, and an Answer button that opens a form for questions (five at most). |
| Telegram | Inline buttons per choice, and per option of a single question. Other questions are answered by the next message. |
| WhatsApp | Reply buttons per choice, and per option of a single question: three at most, then a list message of up to ten rows. Other questions are answered by the next message. |
| Teams | An Adaptive Card: a button per choice, or an input per question and Submit. |

Where a question is answered by the next message, that message is not sent to the agent: a single question takes the whole message, and several take one line each, in order. An option is matched by its number, ID or label; any other text is the answer's own text.

On Discord, Telegram and WhatsApp a button names the request by a short token of its ID, so it still works after a restart, and it is answered in the conversation it was clicked in. A click on a request that was already answered, or has ended, is told so: privately on Slack and Discord, in the button's alert on Telegram, and in a reply on WhatsApp and Teams.

A card (`CardContentEvent`) is posted as a new message, after the text that was streaming when it arrived.

## Restarts

Each conversation's reader writes a checkpoint to the channel store as turns, messages and requests end. A conversation reopened after a restart is read from its checkpoint: what ran while the bot was down is shown once, and a turn that was running finishes in the placeholder it posted before the restart. The first conversation a bot opens also reopens every conversation whose checkpoint shows a running turn or an open request.

## Adapter Packages

The concrete packages provide setup extensions around the generated registration:

- Slack: `AddSlackBot(...)`, `MapSlackWebhook(...)`, optional `AddSlackOAuth(...)`, optional Socket Mode with `AppToken`.
- Discord: `AddDiscordBot(...)`, `MapDiscordWebhook(...)`, optional Gateway forwarding.
- Telegram: `AddTelegramBot(...)` with `MapTelegramWebhook(...)`, or `AddTelegramBotWithPolling(...)` without a public webhook.
- WhatsApp: `AddWhatsappBot(...)`, `MapWhatsappWebhook(...)`.
- Teams: `builder.AddTeamsBot(...)`, `app.MapTeamsBot()`.

Prefer these extensions over the bare generated overloads: they register platform HTTP clients, API clients, format converters, socket or polling services and registry providers.

## Custom Adapters

To write an adapter for another platform, see [Custom Bot Adapters And Source Generation](custom-adapters-and-source-generation.md). To connect a conversation to the runtime without the bot packages, use [Runtime Channels](../channels/overview.md) directly.
