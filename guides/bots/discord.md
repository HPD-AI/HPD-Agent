# Discord Bots

Discord has two useful entry points. Interaction webhooks handle pings, slash commands, buttons, modals, and autocomplete. Gateway mode is required for regular message and reaction events. Each Discord thread, direct message, or channel used through slash commands is one [runtime channel](../channels/overview.md): its messages continue one HPD conversation, also after a restart. How every bot adapter works is in the [Bots Overview](overview.md).

## Quick Start

```csharp
using HPD.Agent.Bots.Discord;
using HPD.Agent.Channels;

builder.Services.AddDiscordBot(options =>
{
    options.PublicKey = builder.Configuration["Discord:PublicKey"]!;
    options.BotToken = builder.Configuration["Discord:BotToken"]!;
    options.ApplicationId = builder.Configuration["Discord:ApplicationId"]!;
    options.Binding = new ChannelBinding.Agent("support-agent");
    options.GatewayToken = builder.Configuration["Discord:GatewayToken"];
    options.GatewayForwardUrl = builder.Configuration["Discord:GatewayForwardUrl"];
}, registerInfrastructure: true);

var app = builder.Build();

app.MapDiscordWebhook("/discord/interactions");
```

`Binding` names who answers: an agent by its id, or a workflow. Without it, the runtime's default agent answers.

## Discord App Setup

In the Discord Developer Portal:

1. Create an application.
2. Copy the Application ID into `Discord:ApplicationId`.
3. Copy the Public Key into `Discord:PublicKey`.
4. Reset and copy the bot token into `Discord:BotToken`.
5. Set the Interactions Endpoint URL to `https://your-domain/discord/interactions`.
6. Invite the bot with `bot` and `applications.commands` scopes.

For Gateway message handling, enable the intents your app needs. Message-based HPD runs usually require server or DM message events plus Message Content Intent. Grant channel permissions such as Send Messages, Send Messages in Threads, Create Public Threads, Read Message History, Add Reactions, and Attach Files as needed.

## Configuration

| Option | Required | Notes |
| --- | --- | --- |
| `PublicKey` | Yes | Verifies Discord interaction signatures. |
| `BotToken` | Yes | Used for follow-up messages and Discord API calls. |
| `ApplicationId` | Yes | Discord application id. |
| `Binding` / `Route` | Optional | Who answers. Without either, the default agent. |
| `Session` | Optional | Chooses the session a new conversation opens. |
| `WhenBusy` | Optional | What a message does while a turn runs; the agent's setting (`Join`) when null. |
| `IdleTimeout` | Optional | A quiet conversation's channel closes after this long; 15 minutes. |
| `GatewayToken` | Gateway only | Enables the hosted Gateway service. Often the same value as `BotToken`. |
| `GatewayForwardUrl` | Gateway only | Absolute public URL for the mapped interaction endpoint. |
| `GatewaySessionDuration` | Optional | Gateway session lifetime. |
| `MentionRoleIds` | Optional | Role ids that should trigger the bot when mentioned. |
| `MaxAttachmentBytes` | Optional | The largest attachment given to the agent; 20 MB. |

Streamed text is edited at most every 1000 ms. Change it with `services.Configure<BotStreamingOptions>("discord", o => o.EditInterval = ...)`.

## Gateway Mode

Gateway mode forwards selected Gateway events into the same generated dispatch path as the webhook endpoint. Configure:

```csharp
options.GatewayToken = builder.Configuration["Discord:GatewayToken"];
options.GatewayForwardUrl = "https://your-domain/discord/interactions";
```

Use Gateway when you want normal messages, role mentions, or reaction-style events. Slash commands and interaction callbacks do not require Gateway.

## Conversations

The conversation's key is `discord` / `{guild}:{channel}:{thread}`, with `@me` as the guild of a direct message and an empty thread outside threads:

- A mention in a thread is that thread's conversation.
- A mention in a direct message is the direct message's conversation.
- A mention at the top level of a server channel starts a thread from the message, and the turn answers there. Discord gives that thread the message's ID, so later mentions in the thread continue the same conversation.
- A slash command is the conversation of the thread or channel it was used in.

Each mention is sent with `ClientInputId` `discord:{message id}`, and each slash command with `discord:i:{interaction id}`, so a redelivered event is answered once.

A message's attachments are downloaded from Discord's CDN and given to the agent with the message. An attachment larger than `MaxAttachmentBytes`, or one that can't be downloaded, is named in the message's text instead.

The adapter answers Discord at once and does the rest after the response; a slash command is deferred, which Discord shows as the bot thinking.

## Replies

A turn started by a mention posts a `...` placeholder with a Stop button and edits it as text streams. A turn started by a slash command edits the command's deferred response instead; its later messages are posted as follow-ups, each once, complete. Long text continues in new messages of at most 2,000 characters. When the turn ends, the Stop button goes; a stopped turn says `(stopped)`, a failed one shows the error's code, and a turn with no text says `(no reply)`.

A message sent while a turn runs joins it (the default `WhenBusy`) and gets a 👀 reaction instead of a reply of its own; with `WhenBusy = Queue` it waits for the next turn and gets the same reaction. A slash command that joins or queues gets a short reply instead, since every interaction must be answered. With `Reject`, the sender is told the bot is busy.

Clicking Stop, or the `/stop` slash command, stops the running turn. `/stop` is not sent to the agent; register it as a slash command of your app to use it.

Cards are posted as embeds with buttons or link buttons, after the text.

## Requests

Every request is posted in the conversation from its prompt:

| Request | Shown as |
| --- | --- |
| Tool permission | Its tool and reason, with a button per choice: approve (green), deny (red), others (grey). |
| Question, or a subagent's question | The questions, an Answer… button and the Discuss and Dismiss choices. Answer… opens a form with a text box per question (Discord allows five); a question's options are listed in its placeholder, and are answered by number, ID or label. |
| Client-tool call | The tool and a Decline button. |
| A request that cannot be answered from Discord | Its text, without buttons. |

A click or a form answers the request as the Discord user who clicked. If the request was already answered or has ended, the user is told privately. When a request closes, its message loses its buttons and says who answered, or that it expired or was cancelled.

## Your Own Code

`DiscordBot.Channels` is the bot's `BotChannels`. Use it to open a conversation, send to it, answer a request, or stop its turn from your own code, with keys built as above. Events the bot does not handle itself are raised for you: `OnButtonClick`, `OnModalSubmit`, `OnReaction` and `OnAutocomplete`.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Endpoint verification fails | `Discord:PublicKey` is wrong or the request body/signature is not preserved. |
| Slash commands work but messages do not | Gateway is not configured, intents are missing, or Message Content Intent is disabled. |
| Gateway starts but no events reach HPD | `GatewayForwardUrl` is missing, wrong, private, or not mapped to `MapDiscordWebhook(...)`. |
| A top-level mention gets no answer | The bot lacks Create Public Threads or Send Messages in Threads in that channel. |
| `/stop` does nothing | The command is not registered for the application. |
| Bot answers in a new conversation after a restart | The runtime keeps channels in memory; configure a durable channel store. |
