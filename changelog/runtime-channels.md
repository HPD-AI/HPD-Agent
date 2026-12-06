# Runtime channels

A channel connects one conversation on a platform, such as a Slack thread or a phone call, to the runtime. The platform's own key finds the session the conversation lives in, so the conversation continues there on every message and after a restart.

## Open a channel and send to it

```csharp
var channel = await runtime.Channels.GetOrOpenAsync(
    new ChannelKey("slack", $"{team}/{channelId}/{threadTs}"),
    new ChannelOptions { Binding = new ChannelBinding.Agent("support") });

await channel.SendAsync(new ChannelInput
{
    Sender = new ChannelParticipant(userId, userName),
    Text = text,
    ClientInputId = $"slack:{eventId}"
});
```

- The first open creates a session and stores the key; later opens reuse it. `ChannelOptions.Session` chooses the session for a key's first open, such as a caller's earlier session.
- `AttachAsync(key, thread, options)` attaches a channel to a thread your application owns instead.
- Who answers is read on every send: `Binding`, or `Route` for routing by lookup. Without either, the default agent answers on thread `main`. `ResolveAsync` reports who would answer without sending.
- Every run a channel starts carries the labels `channel.kind` and `channel.key`.
- `SayAsync` writes a greeting or announcement, and `ReplaceMessageAsync` replaces an assistant message already written, both on the conversation's thread.

## Where keys are stored

The runtime keeps each key's scope, its aliases and a checkpoint in an `IChannelStore`, in memory by default. Keep conversations across restarts with:

```csharp
builder.WithChannelStore("./data/channels");     // files; several processes may share the directory
services.AddHpdBaseChannelStore();                // HPD Base
```

A session or thread belongs to at most one channel. A second key that asks for it is refused with `ChannelScopeInUseException` (code `channel_session_in_use`).

## The channel in tools and middleware

`context.Channel` on hook, function and input contexts is the channel of the run, or null for a run no channel started. It gives the key, the scope, the sender of the input the run answers, and capabilities the adapter adds with `AgentChannel.AddCapability<T>`. Subagents see the same channel.

```csharp
// In a tool: who is asking, and on which platform
if (context.Channel is { Sender: { } sender } channel && channel.Key.Kind == "slack")
    await context.SayAsync($"Looking that up for you, {sender.DisplayName}.");
```

## Removed and changed

| Before | After |
| --- | --- |
| `AgentRuntime.SayAsync(thread, text)` ran on the default agent | `SayAsync(thread, text, options, agentId)`; `options` gives its events labels and an event root |
| — | `AgentRuntime.ReplaceMessageAsync`; `ThreadMessageNotFoundException` |
| A user message could repeat a `MessageId` already on its thread | Refused with `ThreadMessageExistsException` before anything is written |
| After-turn message replacements were written without the execution's ID and labels | They carry them |
| Workflows waited on a lock per node thread | Nodes queue on the thread (`WhenBusy = Queue`); a run finds its lineage from its `workflow.run` label |
| A subagent inside a workflow node turn started again at depth 1 | It counts toward the workflow depth limit |
| — | `FunctionExecutionContext.Labels`, the run's labels |
