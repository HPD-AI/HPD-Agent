# Telegram Bots

Telegram can run through a public webhook or through long polling. Use webhook mode for hosted production apps. Use polling for local development, private hosts, or environments that cannot receive public Telegram webhooks. Each Telegram chat, or forum topic, is one [runtime channel](../channels/overview.md): its messages continue one HPD conversation, also after a restart. How every bot adapter works is in the [Bots Overview](overview.md).

## Webhook Quick Start

```csharp
using HPD.Agent.Bots.Telegram;
using HPD.Agent.Channels;

builder.Services.AddTelegramBot(options =>
{
    options.BotToken = builder.Configuration["Telegram:BotToken"]!;
    options.SecretToken = builder.Configuration["Telegram:SecretToken"];
    options.UserName = builder.Configuration["Telegram:UserName"];
    options.Binding = new ChannelBinding.Agent("support-agent");
    options.Mode = TelegramBotMode.Webhook;
}, registerInfrastructure: true);

var app = builder.Build();

app.MapTelegramWebhook("/telegram/webhook");
```

Then set Telegram's webhook URL:

```bash
curl "https://api.telegram.org/bot$TELEGRAM_BOT_TOKEN/setWebhook" \
  -d "url=https://your-domain/telegram/webhook" \
  -d "secret_token=$TELEGRAM_WEBHOOK_SECRET_TOKEN"
```

When `SecretToken` is configured, HPD verifies Telegram's `x-telegram-bot-api-secret-token` header.

`Binding` names who answers: an agent by its id, or a workflow. Without it, the runtime's default agent answers.

## Polling Quick Start

```csharp
builder.Services.AddTelegramBotWithPolling(options =>
{
    options.BotToken = builder.Configuration["Telegram:BotToken"]!;
    options.UserName = builder.Configuration["Telegram:UserName"];
    options.Binding = new ChannelBinding.Agent("support-agent");
    options.Mode = TelegramBotMode.Polling;
});
```

Do not map `MapTelegramWebhook(...)` in polling mode. Telegram webhooks and polling are mutually exclusive.

## Configuration

| Option | Required | Notes |
| --- | --- | --- |
| `BotToken` | Yes | Telegram bot token. Can also come from `TELEGRAM_BOT_TOKEN`. |
| `SecretToken` | Webhook optional | Verifies webhook requests. Can also come from `TELEGRAM_WEBHOOK_SECRET_TOKEN`. |
| `UserName` | Recommended | Bot username for reliable group mention detection. Can also come from `TELEGRAM_BOT_USERNAME`. |
| `ApiBaseUrl` | Optional | Defaults to Telegram API. Can also come from `TELEGRAM_API_BASE_URL`. |
| `Binding` / `Route` | Optional | Who answers. Without either, the default agent. |
| `Session` | Optional | Chooses the session a new conversation opens. |
| `WhenBusy` | Optional | What a message does while a turn runs; the agent's setting (`Join`) when null. |
| `IdleTimeout` | Optional | A quiet conversation's channel closes after this long; 15 minutes. |
| `Mode` | Yes | `Webhook`, `Polling`, or `Auto`. |
| `LongPolling` | Polling only | Timeout, limit, allowed updates, delete-webhook, and drop-pending-updates options. |

Streamed text is edited at most every 500 ms. Change it with `services.Configure<BotStreamingOptions>("telegram", o => o.EditInterval = ...)`.

`Auto` only produces polling behavior when `AddTelegramBotWithPolling(...)` registered the polling service. The polling service polls only when Telegram has no webhook URL and the runtime does not look serverless.

## Conversations

The conversation's key is `telegram` / `{chat_id}:{message_thread_id}`, with an empty topic for a chat without forum topics. Each forum topic is its own conversation.

Direct messages always process. Groups and channels should mention the bot or use a bot command mention; configure `UserName` for reliable detection.

Each message is sent with `ClientInputId` `telegram:{chat_id}:{message_id}`, so a redelivered update is answered once.

Files in a message (photos, documents, audio, video, voice notes, stickers) are downloaded and given to the agent with the message. A file that cannot be downloaded is named in the message's text instead.

## Replies

A turn posts a `...` placeholder and edits it as text streams; an edit that would not change the text is skipped, since Telegram refuses it. Long text continues in new messages of at most 4,096 characters. When the turn ends, a stopped turn says `(stopped)`, a failed one shows the error's code, and a turn with no text says `(no reply)`.

A message sent while a turn runs joins it (the default `WhenBusy`) and gets a 👀 reaction instead of a reply of its own; with `WhenBusy = Queue` it waits for the next turn and gets the same reaction. With `Reject`, the bot replies that it is busy.

`/stop` (or `/stop@yourbot` in a group) stops the running turn; it is not sent to the agent.

Cards are posted as new messages with inline keyboards, after the text.

## Requests

Every request is posted in the conversation from its prompt, with an inline keyboard:

| Request | Shown as |
| --- | --- |
| Tool permission | Its tool and reason, with a button per choice. |
| Question with options | A button per option, then the Discuss and Dismiss choices. |
| Other questions | The questions, numbered options, and the Discuss and Dismiss choices. The conversation's next message answers them: one line per question when there are several. That message is not sent to the agent. |
| Client-tool call | The tool and a Decline button. |
| A request that cannot be answered from Telegram | Its text, without buttons. |

Telegram's `callback_data` holds 64 bytes, so a button carries a short token of the request's ID and the choice's index rather than the IDs themselves. A click answers the request as the Telegram user who clicked; if it was already answered or has ended, the button's alert says so. When a request closes, its message loses its buttons and says how it closed.

## Your Own Code

`TelegramBot.Channels` is the bot's `BotChannels`. Use it to open a conversation, send to it, answer a request, or stop its turn from your own code, with keys built as above. Button clicks and reactions are raised as `OnButtonClick` and `OnReaction`.

## Capabilities And Limits

| Area | HPD Telegram behavior |
| --- | --- |
| Streaming | Edits the placeholder as output arrives, at most every 500 ms. |
| Text size | Telegram messages split around the 4096 character limit. |
| Files | Inbound files are downloaded into the message; outbound post supports one document per message. |
| Cards | Render as inline keyboards where possible. |
| Callback data | Telegram callback data is limited to 64 bytes. |
| History | Telegram does not expose full historical thread listing; HPD can only use cached/runtime context. |
| Requests | Inline buttons per choice and option; other questions are answered by the next message. |
| Stop | `/stop`. |

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Webhook receives 401/403 | `SecretToken` does not match Telegram's `secret_token`. |
| Polling receives nothing | A webhook may still be set; delete the webhook or enable polling cleanup options. |
| Group messages are ignored | Bot username is missing, the bot was not mentioned, or privacy settings block messages. |
| Bot answers in a new conversation after a restart | The runtime keeps channels in memory; configure a durable channel store. |
