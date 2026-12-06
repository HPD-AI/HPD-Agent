# Slack Bots

Slack reaches HPD through the Events API, Interactivity, slash commands, the OAuth install flow, or Socket Mode. Each Slack thread is one [runtime channel](../channels/overview.md): its messages continue one HPD conversation, also after a restart. How every bot adapter works is in the [Bots Overview](overview.md).

## Quick Start

```csharp
using HPD.Agent.Bots.Slack;
using HPD.Agent.Channels;

builder.Services.AddSlackBot(options =>
{
    options.SigningSecret = builder.Configuration["Slack:SigningSecret"]!;
    options.BotToken = builder.Configuration["Slack:BotToken"]!;
    options.BotUserId = builder.Configuration["Slack:BotUserId"];
    options.AppToken = builder.Configuration["Slack:AppToken"];
    options.Binding = new ChannelBinding.Agent("support-agent");
}, registerDefaultSecretResolver: true);

var app = builder.Build();

app.MapSlackWebhook("/slack/events");
```

`Binding` names who answers: an agent by its id, or a workflow. Without it, the runtime's default agent answers.

## Slack App Setup

Create a Slack app and point these URLs at the route you mapped:

| Slack setting | Value |
| --- | --- |
| Events API request URL | `https://your-domain/slack/events` |
| Interactivity request URL | `https://your-domain/slack/events` |
| Slash command request URL | `https://your-domain/slack/events` |

Subscribe only to the events your app uses. Common events are `app_mention`, `message.channels`, `message.groups`, `message.im`, `message.mpim`, `reaction_added`, `reaction_removed`, `assistant_thread_started`, `assistant_thread_context_changed`, and `app_home_opened`.

Common scopes include `chat:write`, `app_mentions:read`, `channels:history`, `groups:history`, `im:history`, `mpim:history`, `users:read`, `im:write`, `reactions:read`, `reactions:write`, `files:read` (to read files users share) and `files:write`. Native assistant streaming also requires Slack's Assistants feature and the `assistant:write` scope.

## Configuration

| Option | Required | Notes |
| --- | --- | --- |
| `SigningSecret` | Yes for HTTP | Verifies Slack request signatures. |
| `BotToken` | Usually | Bot token for posting, editing and downloading files. |
| `BotUserId` | Optional | The bot's own user; its messages are ignored and its mentions kept. |
| `Binding` / `Route` | Optional | Who answers. Without either, the default agent. |
| `Session` | Optional | Chooses the session a new conversation opens. |
| `WhenBusy` | Optional | What a message does while a turn runs; the agent's setting (`Join`) when null. |
| `IdleTimeout` | Optional | A quiet conversation's channel closes after this long; 15 minutes. |
| `MaxAttachmentBytes` | Optional | The largest shared file given to the agent; 20 MB. |
| `UseNativeStreaming` | Optional | Slack's native streaming in assistant threads. |
| `AppToken` | Socket Mode only | `xapp-...` token with `connections:write`. |

Streamed text is edited at most every 500 ms. Change it with `services.Configure<BotStreamingOptions>("slack", o => o.EditInterval = ...)`.

For single-workspace apps, set `Slack:BotToken`. For multi-workspace apps, the adapter can resolve `slack:BotToken:{teamId}` through the secret resolver. With the default resolver chain, `slack:BotToken` can resolve from environment-style keys such as `SLACK_BOT_TOKEN`.

## Conversations

The conversation's key is `slack` / `{team}:{channel}:{thread_ts}`:

- A channel message, and replies in its thread, are one conversation. The bot always replies in the thread.
- A direct message's top level is one conversation (`thread_ts` empty); a thread in a direct message is its own.
- Slash commands go to the channel's top level, with no thread.

Each message is sent with `ClientInputId` `slack:{channel}:{ts}`, so Slack's `message` and `app_mention` deliveries of the same message, and Slack's retries, are answered once. A slash command uses `slack:cmd:{trigger_id}`.

Files shared in a message are downloaded with the bot token and given to the agent with the message. A file larger than `MaxAttachmentBytes` is named in the message's text instead.

The adapter answers Slack at once and does the rest after the response, so Slack's 3-second deadline is always met.

## Replies

A turn posts a placeholder in the thread with a Stop button, and edits it as text streams. The first message of the turn replaces the placeholder; long text is split into sections of at most 3,000 characters and continues in new messages when needed. When the turn ends, the Stop button goes; a stopped turn says `(stopped)`, a failed one shows the error's code, and a turn with no text says `(no reply)`.

Clicking Stop interrupts that turn.

A message sent while a turn runs joins it (the default `WhenBusy`), and gets an :eyes: reaction instead of a reply of its own. With `WhenBusy = Queue` it gets an :hourglass_flowing_sand: reaction until its own turn starts; with `Reject` its sender gets a private message that the bot is busy.

Cards are posted as Block Kit messages after the text.

### Native Streaming

With `UseNativeStreaming`, a turn in an assistant thread (a thread of a direct message with the app) streams with `chat.startStream`, `chat.appendStream` and `chat.stopStream`, to the user whose message started the turn. Other conversations post and edit a placeholder. A natively streamed message has no Stop button.

## Requests

Every request is posted in the thread from its prompt:

| Request | Shown as |
| --- | --- |
| Tool permission | Its tool and reason, with a button per choice: approve (green), deny (red), others. |
| Question, or a subagent's question | The questions, an Answer button and the Discuss and Dismiss choices. Answer opens a form with a select per question with options and a text box otherwise. |
| Client-tool call | The tool and a Decline button. |
| A request that cannot be answered from Slack | Its text, without buttons. |

A click or a form answers the request as the Slack user who clicked. If the request was already answered or has ended, the user is told privately. When a request closes, its message shows who answered (`Answered by @ada`), or that it expired or was cancelled.

## OAuth

Add Slack OAuth when the HPD host owns installation:

```csharp
builder.Services.AddSlackOAuth(options =>
{
    options.ClientId = builder.Configuration["Slack:OAuth:ClientId"]!;
    options.ClientSecret = builder.Configuration["Slack:OAuth:ClientSecret"]!;
    options.RedirectUri = builder.Configuration["Slack:OAuth:RedirectUri"]!;
});

app.MapSlackOAuth("/slack/install", "/slack/oauth/callback");
```

The default token store is in-memory. Register a durable `ISlackTokenStore` before relying on OAuth installs in production.

## Socket Mode

Set `Slack:AppToken` to enable Socket Mode. Slack's events then arrive over an outbound WebSocket, which suits local development and hosts without a public URL. Socket Mode handles the same messages, slash commands, button clicks and form submissions as the HTTP endpoint.

## Your Own Code

`SlackBot.Channels` is the bot's `BotChannels`. Use it to open a conversation, send to it, or stop its turn from your own code, with keys built as above. Events the bot does not handle itself are raised for you: `OnSlashCommand`, `OnReaction`, `OnBlockAction` (buttons other than the bot's own), `OnViewSubmission` and `OnViewClosed` (modals other than the answer form), `OnAssistantContextChanged` and `OnAppHomeOpened`.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Slack rejects the request | `SigningSecret` is wrong, the body was changed before verification, or the timestamp is outside the replay window. |
| Bot does not answer in a channel | The bot is not invited, event subscriptions are missing, or the mapped URL is not public. |
| Bot answers in a new conversation after a restart | The runtime keeps channels in memory; configure a durable channel store. |
| Shared files are not read | The `files:read` scope is missing, or the file is larger than `MaxAttachmentBytes`. |
| Native streaming is not used | The Assistants feature or scope is missing, or the message is not in an assistant thread. |
| OAuth works, then disappears after a restart | The default install store is in-memory. |
