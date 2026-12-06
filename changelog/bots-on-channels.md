# Bots on runtime channels

This pre-1.0 change runs bot adapters on [runtime channels](../guides/channels/overview.md). Each platform conversation is one channel: the runtime keeps which session it lives in, who answers it, its turns and its requests, and `BotChannels` in `HPD-Agent.Bots.Abstractions` is the shared part every adapter uses. Slack, Discord, Telegram, WhatsApp and Teams all move in this change. It is breaking; there are no aliases.

## Existing conversations start over

Conversation keys changed on every platform, so a thread, chat or conversation that talked to the bot before this change starts a new HPD conversation on its next message; its old session is left as it was.

| Platform | Before | After |
| --- | --- | --- |
| Slack | Session key `slack:{channel}:{thread_ts}` | `slack` / `{team}:{channel}:{thread_ts}` |
| Discord | Session key `discord:{guild}:{channel}:{thread}`; every top-level mention in a channel shared the channel's session, and the thread started from it was bound to that session | `discord` / `{guild}:{channel}:{thread}`; a top-level mention is its own conversation, keyed by the thread started from it (which has the message's ID) |
| Telegram | Session key `telegram:{chat}` or `telegram:{chat}:{topic}` | `telegram` / `{chat}:{topic}`, with an empty topic outside forum topics |
| WhatsApp | Session key `whatsapp:{phone_number_id}:{wa_id}` | `whatsapp` / `{phone_number_id}:{wa_id}` |
| Teams | Session key `teams:{conversation}:{service url}`, base64url-encoded | `teams` / `{conversation id}` |

## Messages are no longer dropped

A message sent while the agent was answering the same conversation used to be dropped: the old thread gate refused it and the bot did not answer. Such a message now joins the running turn by default (`WhenBusy = Join`): the agent reads it before its next model request, and the message gets an acknowledgement, such as a reaction in Slack, instead of a reply of its own. Set `WhenBusy` to `Queue` to answer it in the next turn, or `Reject` to tell its sender the agent is busy.

## What bots now do

- One long-lived reader per conversation shows its output, checkpointed to the runtime's channel store, so a conversation and a running turn continue after a restart.
- Each message is sent with a `ClientInputId` from the platform's message ID, so a redelivered message is answered once.
- A turn replies to the first message it answers.
- Streamed text is throttled, not debounced: 500 ms between edits for Slack and Telegram, 1000 ms for Discord, whole messages for WhatsApp, and every piece appended to the native stream for Teams.
- Every request is shown from its channel prompt; one answered from the platform records who answered, and closed requests say who answered or that they expired.
- Cards are posted as new messages after the text.
- On Slack, a Stop button interrupts the turn.

## Slack

- Conversation key: `slack` / `{team}:{channel}:{thread_ts}`.
- `ClientInputId`: `slack:{channel}:{ts}`, which dedupes `message` and `app_mention`; slash commands use `slack:cmd:{trigger_id}`.
- Questions are answered through a form; client-tool calls can be declined.
- Shared files are downloaded into the message, up to `MaxAttachmentBytes`.
- Native streaming in assistant threads streams to the user whose message started the turn.
- Socket Mode also handles slash commands and form submissions.

See [Slack Bots](../guides/bots/slack.md).

## Discord

- `ClientInputId`: `discord:{message id}` for a mention, `discord:i:{interaction id}` for a slash command.
- A turn posts a placeholder and edits it at most every 1000 ms; a slash command's turn edits its deferred response, and its later messages are follow-ups.
- A joined or queued mention gets a 👀 reaction; a joined or queued slash command gets a short reply.
- Requests are posted as text saying they can't be answered from Discord, and stay pending; they were not shown before.
- Attachments stay links in the text.

See [Discord Bots](../guides/bots/discord.md).

## Telegram

- `ClientInputId`: `telegram:{chat}:{message_id}`.
- A turn posts a placeholder and edits it at most every 500 ms.
- A joined or queued message gets a 👀 reaction.
- Requests are posted as text saying they can't be answered from Telegram, and stay pending; permission requests were denied automatically before.
- Files are downloaded into the message; one that cannot be read is named in the text.

See [Telegram Bots](../guides/bots/telegram.md).

## WhatsApp

- `ClientInputId`: `whatsapp:{wamid}`.
- Each assistant message is sent once, complete.
- A joined or queued message gets a 👀 reaction.
- Requests are sent as text saying they can't be answered from WhatsApp, and stay pending; permission requests were denied automatically before.
- Media is downloaded into the message; media that cannot be read is named in the text.

See [WhatsApp Bots](../guides/bots/whatsapp.md).

## Teams

- `ClientInputId`: `teams:{conversation id}:{activity id}`; `ITeamsTurn` carries the activity ID and sender.
- The answer still streams natively within the Teams turn of the message that started it. A joined message is answered by the running turn's stream; a queued one keeps its Teams turn open until its own turn runs.
- Tool permissions are Adaptive Cards answered through the channel, with the Teams user recorded; other requests are sent as text.
- Cards are sent as new messages instead of the stream's final message.
- Until proactive output lands, Teams does not show output after the message's Teams turn ended, turns read back after a restart, turns no Teams message started (such as `SayAsync`), requests or cards raised with no Teams turn open, or a request's close.

See [Teams Bots](../guides/bots/teams.md).

## Removed and changed

| Before | After |
| --- | --- |
| `BotStreamingRunner`, `BotStreamingRequest`, `BotStreamingCallbacks` | `BotChannels` reads each conversation's output and calls the adapter's `IBotChannelRenderer` |
| `BotThreadGate` (a busy conversation dropped the message) | The channel's admission: `WhenBusy` (`Join` by default), `Queue` or `Reject` |
| `PlatformSessionMapper`, `TryAddPlatformSessionMapper()` | The runtime's channel store maps each `ChannelKey` to its session; `BotChannelConfig.Session` picks the session of a new conversation |
| `BotDebounceTimer` | `BotStreamThrottle` |
| `BotStreamingOptions.Strategy`, `BotStreamingOptions.DebounceMs` | `BotStreamingOptions.EditInterval` (null for whole messages), generated from `[HpdStreaming]` |
| Generated registration registered the session mapper | Generated registration registers the named `BotStreamingOptions` only |
| `[HpdPermissionHandler]` was internal and not wired | Public; marks `ValueTask<string?> M(BotRequest, CancellationToken)`, which the generator uses to implement `IBotChannelRenderer.RenderRequestAsync` (HPDA012) |
| `HpdStreamingAttribute.DebounceMs` | `HpdStreamingAttribute.EditIntervalMs` |
| `SlackBotConfig.AgentId`, `DiscordBotConfig.AgentId`, `TelegramBotConfig.AgentId`, `WhatsAppBotConfig.AgentId`, `TeamsBotConfig.AgentId`, and their `ResolveAgentId()` | `Binding` (such as `new ChannelBinding.Agent("support")`) or `Route`, from `BotChannelConfig`, which every bot config now derives from |
| `SlackBotConfig.StreamingDebounceMs`, `DiscordBotConfig.StreamingDebounceMs`, `TelegramBotConfig.StreamingDebounceMs` | `services.Configure<BotStreamingOptions>("slack" / "discord" / "telegram", o => o.EditInterval = ...)` |
| `SlackBotConfig.PermissionTimeout` | Removed: requests wait as the agent's request settings say |
| Slack session key `slack:{channel}:{thread_ts}` | Channel key `slack` / `{team}:{channel}:{thread_ts}`; existing Slack threads start new conversations |
| `SlackBot` constructor took a session mapper | `SlackBot(IOptions<SlackBotConfig>, HPDAgentHost, SlackApiClient, IOptionsMonitor<BotStreamingOptions>?, ILogger<SlackBot>?)`; `SlackBot.Channels` is its `BotChannels` |
| `SlackThreadId` | Removed; the conversation key replaces it |
| `DiscordBot` constructor took a session mapper | `DiscordBot(IOptions<DiscordBotConfig>, HPDAgentHost, DiscordApiClient?, IOptionsMonitor<BotStreamingOptions>?, ILogger<DiscordBot>?)`; `DiscordBot.Channels` is its `BotChannels` |
| `TelegramBot` constructor took a session mapper | `TelegramBot(IOptions<TelegramBotConfig>, HPDAgentHost, ITelegramBotClient?, IOptionsMonitor<BotStreamingOptions>?, IHttpClientFactory?, ILogger<TelegramBot>?)`; `TelegramBot.Channels` is its `BotChannels` |
| `WhatsAppBot` constructor took a session mapper | `WhatsAppBot(IOptions<WhatsAppBotConfig>, HPDAgentHost, WhatsAppApiClient?, IOptionsMonitor<BotStreamingOptions>?, ILogger<WhatsAppBot>?)`; `WhatsAppBot.Channels` is its `BotChannels` |
| `TeamsBot(IOptions<TeamsBotConfig>, HPDAgentHost, PlatformSessionMapper)` | `TeamsBot(IOptions<TeamsBotConfig>, HPDAgentHost, IOptionsMonitor<BotStreamingOptions>?, ILogger<TeamsBot>?)`; `TeamsBot.Channels` is its `BotChannels`, and `TeamsBot` is `IAsyncDisposable` |
| Discord, Telegram and WhatsApp denied or dropped permission requests | Requests are shown as text and stay pending until answered elsewhere or ended |
| Teams permission card data `permissionId`, `sourceName`, `choiceId` | `requestId`, `choiceId`, answered through `BotChannels.RespondAsync` |
| Teams streaming options `Strategy = Native`, `DebounceMs = 0` | `EditInterval = TimeSpan.Zero` |
| `SlackSelectedOption.Text` was `SlackTextObject` | `SlackPlainText` |
| `SlackPermissionContext` | Removed; requests are shown from `BotRequest.Prompt` |
