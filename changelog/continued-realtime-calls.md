# Continued realtime calls

This pre-1.0 change fixes a realtime call that continues a conversation, such as a caller's second call on the same thread. See [On A Realtime Model](../guides/audio/voice-calls.md#on-a-realtime-model) and [Greeting](../guides/audio/voice-calls.md#greeting).

Before, the new call's realtime session was sent only the caller's earlier lines, not the agent's replies. They went as the input of the first response (OpenAI `response.input`), which, per OpenAI's API reference, "creates a new context for this Response instead of using the default conversation". So the first reply answered the earlier call's question, not the caller's new one. The caller was also greeted again.

## What it does

- A realtime session is given the same history a chat model gets (the run's messages, after history reduction and middleware), as conversation items (`conversation.item.create`), in order, before the caller's first turn:
  - user, assistant and system lines as text (assistant text as OpenAI `output_text`);
  - an earlier spoken turn as its transcript;
  - tool calls and their results as function call and function call output items.
- Each later turn sends only the messages the session has not seen. The session's own replies and the tool results it was sent are never sent back.
- No response request carries input items any more, on calls or off them: the model answers the session's conversation.
- Outside a call, a run about a different conversation than the agent's open session gets a new session.
- A call that continues a conversation is not greeted, on chat and realtime models alike. That is a caller's later call after they said something on an earlier one, or a call on a thread with messages. A thread holding only greetings still gets the greeting (subject to `GreetingRedialWindow`).

## Changed

| Where | What |
| --- | --- |
| `HPD-Agent` | `RealtimeProviderProtocolSnapshotV1.SubmittedUserMessageCount` is now `SeenMessageCount` (internal). |
| `HPD-Agent.Voice` | `CallStartedContext.ContinuesConversation` is true for a caller's own channel once the caller has spoken on its thread. Before, it was true only for calls on an application's thread. |
| OpenAI provider | An assistant message item is sent with `output_text` content. Microsoft.Extensions.AI 10.11 sends `input_text`, which OpenAI takes only for user and system messages. |
