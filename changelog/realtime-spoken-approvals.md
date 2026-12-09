# Spoken approvals on realtime calls

This pre-1.0 change lets a caller answer a permission request by voice on a call to a realtime agent, on browser and phone calls alike. See [Approvals](../guides/audio/voice-calls.md#approvals).

Before, a realtime call answered by keypad only. A browser call has no keypad, so the agent said "I'm waiting for someone to approve this." and waited for another client. The caller's words while a request waited also stayed in the provider's input buffer and went to the model with their next turn.

## What it does

- While a request waits, the caller's speech is sent to the realtime session as an answer, not a turn: the model is not asked to reply to it.
- The provider's transcript of the answer is matched as on a chat call: yes and no words, a choice's name or number. An unclear answer, or no transcript within about 3 seconds, is asked once more, then denied.
- Before the answer is given, it is removed from the model's conversation (OpenAI `conversation.item.delete`), so the model's context holds the tool call and its result, as the thread does. A provider that cannot remove items keeps it there.
- The caller's transcript events (`UserAudioTranscriptDeltaEvent`, `UserAudioTranscriptCompletedEvent`) are published for the answer, with no stored message, as on a chat call.
- If the request is answered elsewhere first, the caller's words are an ordinary turn and the model replies.
- Keys still answer on phone lines with `SpeechOrDtmf`.
- The caller's transcript of each turn is published as it arrives, also while the turn waits on a request, under that turn's message.
- A denied request ends the turn with no reply, as on a chat call; the caller's next turn gets its own reply. Before, it got the reply to the denial.

## New API

| Where | What |
| --- | --- |
| `HPD-Agent` | `RealtimeCallSession.CommitAnswerAsync(messageId, ct)` returns a `RealtimeCallAnswer`: `ReadTranscriptAsync`, `DeleteAsync`, `ContinueAsTurn`, `MessageId`, `ItemId`. |
| `HPD-Agent` | `DeleteConversationItemRealtimeClientMessage` and `ConversationItemDeletedRealtimeServerMessage`. |
| OpenAI provider | Sends the delete as `conversation.item.delete`, maps `conversation.item.deleted`, and sets `ErrorRealtimeServerMessage.OriginatingMessageId` from the error's `event_id`. |

`RealtimeCallSession` now reads its provider session for the whole call and queues the events for the call's turns. Realtime runs outside a call are unchanged.

## Fixed: second calls on a thread

A second realtime call on the same thread failed on the caller's first turn: OpenAI refused the earlier call's turns, sent as items under their 36-character message IDs (`string_above_max_length`; item IDs take at most 32 characters). Item IDs now fit: a longer message ID is sent as a short ID derived from it, the same each time.
