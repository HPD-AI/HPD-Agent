# WhatsApp Bots

WhatsApp uses Meta's Cloud API webhook. HPD handles the verification challenge, verifies signed POST requests, and sends replies through the Graph API. Each WhatsApp user's chat with your number is one [runtime channel](../channels/overview.md): its messages continue one HPD conversation, also after a restart. How every bot adapter works is in the [Bots Overview](overview.md).

## Quick Start

```csharp
using HPD.Agent.Bots.WhatsApp;
using HPD.Agent.Channels;

builder.Services.AddWhatsappBot(options =>
{
    options.AccessToken = builder.Configuration["WhatsApp:AccessToken"]!;
    options.AppSecret = builder.Configuration["WhatsApp:AppSecret"]!;
    options.PhoneNumberId = builder.Configuration["WhatsApp:PhoneNumberId"]!;
    options.VerifyToken = builder.Configuration["WhatsApp:VerifyToken"]!;
    options.Binding = new ChannelBinding.Agent("support-agent");
}, registerInfrastructure: true);

var app = builder.Build();

app.MapWhatsappWebhook("/whatsapp/webhook");
```

`Binding` names who answers: an agent by its id, or a workflow. Without it, the runtime's default agent answers.

## Meta Setup

In Meta for Developers:

1. Create or select an app with the WhatsApp product.
2. Find the Phone Number ID and configure `WhatsApp:PhoneNumberId`.
3. Configure an access token for sends. Use a permanent system-user token for production.
4. Copy the App Secret into `WhatsApp:AppSecret`.
5. Set the webhook callback URL to `https://your-domain/whatsapp/webhook`.
6. Set the webhook verify token to the same value as `WhatsApp:VerifyToken`.
7. Subscribe the webhook to `messages`.

## Configuration

| Option | Required | Notes |
| --- | --- | --- |
| `AccessToken` | Yes | Graph API token. Can also come from `WHATSAPP_ACCESS_TOKEN`. |
| `AppSecret` | Yes | Verifies `x-hub-signature-256`. Can also come from `WHATSAPP_APP_SECRET`. |
| `PhoneNumberId` | Yes | WhatsApp Cloud API phone number id. Can also come from `WHATSAPP_PHONE_NUMBER_ID`. |
| `VerifyToken` | Yes | GET challenge token. Can also come from `WHATSAPP_VERIFY_TOKEN`. |
| `ApiVersion` | Optional | Defaults to `v25.0`. |
| `ApiUrl` | Optional | Defaults to `https://graph.facebook.com`; can also come from `WHATSAPP_API_URL`. |
| `UserName` | Optional | Defaults to `whatsapp-bot`; can also come from `WHATSAPP_BOT_USERNAME`. |
| `Binding` / `Route` | Optional | Who answers. Without either, the default agent. |
| `Session` | Optional | Chooses the session a new conversation opens. |
| `WhenBusy` | Optional | What a message does while a turn runs; the agent's setting (`Join`) when null. |
| `IdleTimeout` | Optional | A quiet conversation's channel closes after this long; 15 minutes. |

## Webhook Verification And Signing

The mapped route accepts GET and POST:

| Request | Behavior |
| --- | --- |
| GET | Expects `hub.mode=subscribe`, matching `hub.verify_token`, and responds with `hub.challenge`. |
| POST | Requires `x-hub-signature-256`, verified as HMAC-SHA256 over the raw body using `AppSecret`. |

Invalid verification returns `403`. Invalid signatures return `401`. Unsupported methods return `405`.

## Capabilities And Limits

| Area | HPD WhatsApp behavior |
| --- | --- |
| Inbound content | Text, image, document, audio, voice, video, sticker, and location. |
| Inbound actions | Interactive button replies, list replies, legacy button replies, and reactions. |
| Outbound content | Text, card fallback text, reply buttons, list messages, reactions, read receipts, and typing indicators. |
| Streaming | Buffered: each message is sent once, complete. WhatsApp cannot edit a message. |
| Text size | Messages are chunked around the 4096 character limit. |
| History | WhatsApp does not expose thread history to HPD. |
| Requests | Reply buttons, or a list message beyond three; other questions are answered by the next message. |
| Stop | The message `stop`. |

WhatsApp also enforces the 24-hour customer service window. HPD does not bypass that policy; Meta rejects sends that require approved templates.

## Cards And Buttons

HPD renders cards as WhatsApp reply buttons when possible:

- 1-3 non-link buttons become WhatsApp reply buttons.
- Button titles are limited to 20 characters.
- Headers are limited to 60 characters.
- Bodies are limited to 1024 characters.
- Link buttons or more than 3 buttons fall back to text.

Cards are sent as new messages, after the text.

## Conversations

The conversation's key is `whatsapp` / `{phone_number_id}:{wa_id}`. Thread IDs in events and in `PostMessageAsync` use `whatsapp:{PhoneNumberId}:{UserWaId}`; the channel id is `whatsapp:{PhoneNumberId}`.

Each message is sent with `ClientInputId` `whatsapp:{wamid}`, so Meta's retries of a webhook are answered once. The message is marked read with a typing indicator as soon as it is received.

Media in a message is downloaded through the Graph API and given to the agent with the message; a location is given as GeoJSON. Media that cannot be downloaded is named in the message's text instead.

## Replies

WhatsApp has no placeholder: each assistant message is sent once, when it completes, split into messages of at most 4,096 characters. A stopped turn adds `(stopped)`, and a failed one the error's code.

A message sent while a turn runs joins it (the default `WhenBusy`) and gets a 👀 reaction instead of a reply of its own; with `WhenBusy = Queue` it waits for the next turn and gets the same reaction. With `Reject`, the bot replies that it is busy.

The message `stop` (any case) stops the running turn; it is not sent to the agent.

## Requests

Every request is sent from its prompt. Its choices, and the options of its only question, become reply buttons; with more than three they become a list message with a Choose button and up to ten rows. Titles are cut to WhatsApp's limits (20 characters for a button, 24 for a row).

| Request | Shown as |
| --- | --- |
| Tool permission | Its tool and reason, with a button per choice. |
| Question with options | A button or row per option, then the Discuss and Dismiss choices. |
| Other questions | The questions and the Discuss and Dismiss choices. The conversation's next text message answers them: one line per question when there are several. That message is not sent to the agent. |
| Client-tool call | The tool and a Decline button. |
| A request that cannot be answered from WhatsApp, or with more than ten buttons | Its text, without buttons. |

A tap answers the request as the WhatsApp user who tapped; if it was already answered or has ended, the bot replies so. A sent WhatsApp message cannot be edited, so a closed request's message stays as it was.

## Your Own Code

`WhatsAppBot.Channels` is the bot's `BotChannels`. Use it to open a conversation, send to it, answer a request, or stop its turn from your own code, with keys built as above. Button replies and reactions are raised as `OnButtonClick` and `OnReaction`.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Meta verification fails | Callback URL is wrong, route is not mapped, or `VerifyToken` does not match. |
| POSTs are rejected | `AppSecret` is wrong or the signed raw body changed before verification. |
| Messages do not arrive | The webhook is not subscribed to `messages`, or the phone number/business setup is incomplete. |
| Sends fail | Token expired, `PhoneNumberId` is wrong, or the 24-hour/template policy applies. |
| Bot answers in a new conversation after a restart | The runtime keeps channels in memory; configure a durable channel store. |
