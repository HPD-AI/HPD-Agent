# Bots answer requests and stop turns on every platform

This pre-1.0 change finishes [bots on runtime channels](bots-on-channels.md) for Discord, Telegram, WhatsApp and Teams. Every platform now answers every request it can, has a stop control, and Teams posts output outside the Teams turn. There are no aliases.

## Requests are answered on every platform

Discord, Telegram and WhatsApp used to post each request as text saying it couldn't be answered there; the request waited until your own code answered it. They now show answer controls, and Teams answers questions as well as permissions:

| Platform | Before | After |
| --- | --- | --- |
| Discord | Text only | A button per choice; an Answer… button opens a form for questions (five at most). |
| Telegram | Text only | Inline buttons per choice and per option of a single question; other questions are answered by the next message. |
| WhatsApp | Text only | Reply buttons, or a list message beyond three; other questions are answered by the next message. |
| Teams | A card for permissions; other requests as text | A card for every request: choices as buttons, questions as inputs with Submit. |

A message that answers a question is not sent to the agent. A click on a request that was already answered, or has ended, is told so. Telegram's `callback_data` holds 64 bytes, so buttons on Discord, Telegram and WhatsApp carry a short, stable token of the request's ID and the choice's index; they keep working after a restart.

If your code answered requests from these platforms itself (such as by watching for the "can't be answered" text), remove it or use permission middleware for requests that should be answered automatically.

## Stop

| Platform | Stop control |
| --- | --- |
| Discord | A Stop button on the placeholder, and the `/stop` slash command (register it for your app). |
| Telegram | `/stop`. |
| WhatsApp | The message `stop`. |
| Teams | `/stop`. Teams' own Stop on a native stream is not reported to the bot by the Agents SDK. |

A stop command is not sent to the agent; the turn ends as cancelled and says `(stopped)`.

## Discord attachments are downloaded

A message's attachments are downloaded into the message, as on the other platforms, instead of being linked in its text. `DiscordBotConfig.MaxAttachmentBytes` (20 MB) sets the largest; a larger one is named in the text.

## Teams posts proactively

Teams used to show output only while the Teams turn of a message was open; anything else was dropped. The bot now keeps each conversation's reference and the adapter that received it when the conversation opens, and posts other output proactively: turns started from your own code, requests and cards raised after the Teams turn ended, and turns read back after a restart. Proactive text is sent a message at a time, when each completes.

The Agents SDK's proactive continuation (`[ContinueConversation]`) no longer replies "Teams proactive continuation received."; it opens the conversation's channel, so its output is posted again after a restart. A message with file uploads and no text is now sent to the agent instead of being ignored.

See [Bots Overview](../guides/bots/overview.md#requests-and-cards), [Discord Bots](../guides/bots/discord.md), [Telegram Bots](../guides/bots/telegram.md), [WhatsApp Bots](../guides/bots/whatsapp.md) and [Teams Bots](../guides/bots/teams.md).
