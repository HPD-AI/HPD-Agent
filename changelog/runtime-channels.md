# Runtime channels

The guide is [Runtime Channels](../guides/channels/overview.md).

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
- Who answers is chosen on every send and never stored: `Binding`, or `Route` for routing by lookup, which is called each time. Without either, the default agent answers on thread `main`. An open channel keeps the options it was opened with, so a changed `Binding` applies from the key's next open, such as after a restart. `ResolveAsync` reports who would answer without sending.
- Every run a channel starts carries the labels `channel.kind` and `channel.key`.
- `SayAsync` writes a greeting or announcement, and `ReplaceMessageAsync` replaces an assistant message already written, both on the conversation's thread.

## Read what the channel says

```csharp
await foreach (var output in channel.ReadOutputAsync(ThreadSetReadStart.After(checkpoint.Cursor), ct))
{
    switch (output)
    {
        case ChannelOutput.TextDelta delta: await platform.AppendAsync(delta.MessageId, delta.Text); break;
        case ChannelOutput.TextCompleted done: await platform.FinishAsync(done.MessageId, done.Text); break;
        case ChannelOutput.Request { Prompt: { Answerable: true } prompt } request:
            await platform.ShowButtonsAsync(request.RequestId, prompt); break;
        case ChannelOutput.TurnFailed failed: await platform.PostAsync($"Something went wrong ({failed.SafeCode})."); break;
    }
    await runtime.ChannelStore.SetCheckpointAsync(channel.Key, new ChannelCheckpoint(output.Cursor));
}
```

- Only the channel's own conversation turns become turn and text outputs. A subagent's text, another thread's, and text written by code outside the channel arrive as `Other`.
- Requests come from anywhere in the channel's scope, with a `ChannelRequestPrompt` that says what to show and builds the response. Answer with `channel.RespondAsync(requestId, prompt.CreateChoiceResponse(choiceId), sender)`. Core describes permission, question, parent question and client tool requests; packages add theirs with `AddRequestPrompt`.
- `Beginning`, `After(cursor)` or `Live`. Each output's cursor resumes after it; inside a message the cursor stays before the message, so the message is read again whole. A reader that falls behind throws `ThreadSetObservationFellBehindException` and resumes from its cursor; the channel stays open. `CloseAsync` ends every reader.
- `InterruptAsync(interruptId)` cancels the conversation's running turn. A repeat with the same ID answers with the first result and never cancels a later turn.
- `GetPendingRequests()` lists the requests open in the channel's scope, each with its prompt (`ChannelPendingRequest`), for an adapter that attaches or resumes.

## Greet a new conversation

Shared middleware gets `OnChannelOpenedAsync` once per key, when its conversation is first stored and before its first input. It fires again only when the key is stored again: after a `Persist = false` channel closes, or after `ChannelStore.RemoveAsync(key)`.

```csharp
public Task OnChannelOpenedAsync(ChannelOpenedContext context, CancellationToken ct) =>
    context.SayAsync("Hi! I'm the support assistant.", ct).AsTask();
```

Input sent while the hook runs waits for it, up to `AgentRuntimeBuilder.WithChannelOpenedTimeout` (5 s by default). A hook that throws reaches `OnErrorAsync` with `ErrorSource.Channel`, and the conversation goes on.

## Answer with a workflow

```csharp
new ChannelOptions { Binding = new WorkflowBinding("triage") }
```

Each input is one turn of the conversation thread (`main` by default): the input is written as a user message, the workflow runs with its text, and the run's `Output` is the reply, with no model call. Readers see `TurnStarted`, the reply and `TurnFinished`, as for an agent; node turns arrive as `Other`. A failed run ends the turn with `TurnFailed` (`WorkflowRunFailedException`), and cancelling the turn cancels the run. Approvals arrive as `Request` with Approve and Reject. The turn runs as the runtime's default agent, and the runtime needs the workflow feature at build (`AddWorkflow` or `WithWorkflowStore`).

## Close a channel

`CloseAsync(reason, cancelTurnsAfter)` ends every reader and completes `Completion`. With no `cancelTurnsAfter` the channel's running turns go on (a bot); `TimeSpan.Zero` cancels them; any other value lets them run that long first. Disposing the runtime closes every channel and drains its turns. A fault in a binding handler or an observation ends the channel: readers throw it and `Completion` faults. A failed turn does not: it is `TurnFailed` output.

## Where keys are stored

The runtime keeps each key's scope, its aliases and a checkpoint in an `IChannelStore`, in memory by default. Keep conversations across restarts with:

```csharp
builder.WithChannelStore("./data/channels");     // files; several processes may share the directory
services.AddHpdBaseChannelStore();                // HPD Base
```

A session or thread belongs to at most one channel, and a session is either one session channel's or split among thread channels, one per thread. A key that asks for a scope in use is refused with `ChannelScopeInUseException` (code `channel_session_in_use`), which names the key in the way and the scope it holds.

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
| — | `RespondInputEvent.ResponderId`, stored with the response |
| A replaying observation opened while a message was streaming lost the message's early text | It reads the message whole |
| — | `IAgentMiddleware.OnChannelOpenedAsync`, `ChannelOpenedContext`, `ErrorSource.Channel`, `AgentRuntimeBuilder.WithChannelOpenedTimeout` |
| `ChannelSendContext` was a record a handler read and ran input from itself | A class whose `RunAsync(input)` runs input as the channel's run, so closing the channel cancels it |
| — | `WorkflowBinding`, `WorkflowRunFailedException`, `ChannelInput.ToUserMessage()` |
| A package's input could write messages only by running a model turn | `AgentInputContext.CommitMessagesAsync` and `Labels`; an input type returns its user messages from `AgentInputEvent.UserMessages` |
| Workflow node runs carried only workflow labels | A run a channel turn starts, directly or through a workflow tool, carries `channel.kind` and `channel.key` too |
| — | `ChannelPendingRequest`; `AgentChannel.GetPendingRequests()` returns it, with the request's prompt |
| A forked thread's copied events kept the labels of the run that wrote them | Copies drop `channel.kind` and `channel.key`, so a fork of a channel's conversation is not that conversation |
