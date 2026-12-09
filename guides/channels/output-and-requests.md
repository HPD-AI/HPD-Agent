# Channel Output And Requests

An adapter sends a channel's output to its platform, shows its requests, and answers them. This page covers reading output, resuming after a restart, requests, interrupting a turn, and writing to the conversation without a model call. Opening channels and choosing who answers are in [Runtime Channels](overview.md).

## Read The Output

```csharp
var checkpoint = await runtime.ChannelStore.GetCheckpointAsync(channel.Key);
var from = checkpoint is null ? ThreadSetReadStart.Beginning : ThreadSetReadStart.After(checkpoint.Cursor);

await foreach (var output in channel.ReadOutputAsync(from, cancellationToken))
{
    switch (output)
    {
        case ChannelOutput.TextDelta delta:
            await platform.AppendAsync(delta.MessageId, delta.Text);
            break;
        case ChannelOutput.TextCompleted completed:
            await platform.FinishAsync(completed.MessageId, completed.Text);
            break;
        case ChannelOutput.Request { Prompt: { Answerable: true } prompt } request:
            await platform.ShowButtonsAsync(request.RequestId, prompt);
            break;
        case ChannelOutput.TurnFailed failed:
            await platform.PostAsync($"Something went wrong ({failed.SafeCode}).");
            break;
    }

    await runtime.ChannelStore.SetCheckpointAsync(channel.Key, new ChannelCheckpoint(output.Cursor));
}
```

`ReadOutputAsync` reads every event in the channel's scope, from where you start, then live. Each call is its own read, so several readers can follow one channel. Closing the channel ends every read: the enumeration completes.

| Start | Reads |
| --- | --- |
| `ThreadSetReadStart.Beginning` | The whole conversation, then live. |
| `ThreadSetReadStart.After(cursor)` | What follows a cursor an output carried, then live. |
| `ThreadSetReadStart.Live` | Only what is published after the read opens. A message already streaming then arrives as `Other`. |

Every output carries `IsLive`, false while history is replayed, and `Cursor`, where to resume after it. A message's text arrives once: live, as the chunks the model streamed; replayed, as one `TextDelta` with the stored text.

## Know The Output Cases

| Case | When | Carries |
| --- | --- | --- |
| `TurnStarted` | A conversation turn started. | `AgentId`, and `Inputs` with each input's sender. |
| `TextStarted` | An assistant message of a conversation turn started. | `MessageId`, `AgentId` |
| `TextDelta` | More text of that message. | `MessageId`, `Text` |
| `TextCompleted` | The message ended. | `MessageId`, the whole `Text` |
| `TextReplaced` | An assistant message of a conversation turn was replaced. | `MessageId`, the new `Text` |
| `Request` | A request opened anywhere in the scope, inner threads included. | `RequestId`, `Prompt` |
| `RequestClosed` | A request in the scope closed, here or elsewhere. | `RequestId`, `Reason`, `ResponderId` |
| `TurnFinished` | A conversation turn succeeded or was cancelled. | `Outcome`: `Succeeded` or `Cancelled` |
| `TurnFailed` | A conversation turn failed. | `SafeCode`: the error's type, never its message |
| `Other` | Everything else. | |

Every case carries `Source`, the event and its route, so an adapter can show anything `Other` holds, such as tool calls, reasoning or a subagent's progress.

### Conversation Turns And Other Turns

Turn, text and replacement cases come only from the channel's conversation turns:

- In session scope, a turn on a top-level thread of the session whose events carry this channel's `channel.key` label: the turns the channel starts, the follow-up turns that answer its messages, and its own `SayAsync` and `ReplaceMessageAsync`.
- In thread scope, a turn on the attached thread.

Everything else in the scope arrives as `Other`: a subagent's turns and text, a workflow's node turns, another thread's turns, and text written to the thread by code outside the channel, such as `runtime.SayAsync`. Requests are the exception: they come from anywhere in the scope.

## Resume After A Restart

Save each output's cursor as the channel's checkpoint, and read after it when the channel opens again:

```csharp
await runtime.ChannelStore.SetCheckpointAsync(
    channel.Key,
    new ChannelCheckpoint(output.Cursor, AdapterState: platformMessageTs));
```

`ChannelCheckpoint` holds the `Cursor` and one opaque string, `AdapterState`, for the adapter's own small state, such as the platform message it is editing. The store keeps one checkpoint per key, and the key must be stored. `ListCheckpointsAsync()` returns every key with a checkpoint, for an adapter that resumes its conversations on startup:

```csharp
await foreach (var (key, saved) in runtime.ChannelStore.ListCheckpointsAsync(cancellationToken))
{
    var channel = await runtime.Channels.GetOrOpenAsync(key, options, cancellationToken);
    _ = ForwardAsync(channel, ThreadSetReadStart.After(saved.Cursor), saved.AdapterState);
}
```

A cursor never lands inside a message. While a message is open, outputs carry the cursor from before the message started, so resuming reads the message again whole, from `TextStarted`. `TextCompleted` carries the cursor after the message. An adapter that resumes inside a message replaces what it showed of it.

Closing a `Persist = false` channel, or `ChannelStore.RemoveAsync`, removes the checkpoint with the key.

### Fall Behind

A reader that falls behind the live events throws `ThreadSetObservationFellBehindException` after the outputs already buffered. Only that read ends; the channel stays open. Read again after the exception's cursor:

```csharp
var from = ThreadSetReadStart.Beginning;
while (true)
{
    try
    {
        await foreach (var output in channel.ReadOutputAsync(from, cancellationToken))
        {
            await ForwardAsync(output);
            from = ThreadSetReadStart.After(output.Cursor);
        }
        break;   // the channel closed
    }
    catch (ThreadSetObservationFellBehindException behind)
    {
        from = ThreadSetReadStart.After(behind.Cursor);
    }
}
```

A reader that only wants live output, such as a voice call, reads `ThreadSetReadStart.Live` again instead.

A fault ends the channel instead: every read throws it. See [Faults](overview.md#faults).

## Answer A Request

A `Request` output carries a `ChannelRequestPrompt` that says what to show and builds the response, so an adapter does not switch over request types:

| Member | Meaning |
| --- | --- |
| `Title`, `Text` | What to show, such as the tool that asks for permission and the reason. |
| `Choices` | `ChannelRequestChoice(Id, Label, Kind)`; `Kind` is `Approve`, `Deny` or `Other`, for styling. |
| `Questions` | Questions to answer, when the request asks any. |
| `Answerable` | False when the channel cannot answer it, such as a client tool only a named client runs. Show it, but do not offer to answer. |
| `CreateChoiceResponse(choiceId)` | Builds the response for a choice. |
| `CreateAnswersResponse(answers, outcome)` | Builds the response for answers to `Questions`; null when there are none. |

Answer with `RespondAsync`, naming who answered:

```csharp
var result = await channel.RespondAsync(
    request.RequestId,
    prompt.CreateChoiceResponse(choiceId),
    by: new ChannelParticipant(userId, userName));

if (result.Status == AgentRespondStatus.NotFound)
    await platform.PostAsync("That request was already answered.");
```

The answer goes to the request's own session, thread and execution. `by.Id` is stored with the response as the responder, unless the response names one of its own. `RespondAsync` returns `AgentRespondStatus.NotFound` for a request that is not pending in the channel's scope, including one already answered. A response that is not a response event, or that answers another request, throws `ArgumentException`.

Core prompts for its own request types:

| Request | Prompt |
| --- | --- |
| `PermissionRequestEvent` | The permission's choices; their decision kinds map to `Approve`, `Deny` and `Other`. |
| `UserQuestionRequestEvent` | "Question for you": the questions, answered with `CreateAnswersResponse`, and the choices `discuss` and `dismiss`. |
| `ParentQuestionRequestEvent` | "Question from a subagent", answered the same way. |
| `ClientToolInvokeRequestEvent` | A `decline` choice. Not answerable when it targets a named client. |

With the workflow feature, a workflow approval offers `approve` and `reject`. `Prompt` is null for a request no prompter knows; the event is in `Source`.

`RequestClosed` reports every way a request ends: `Answered`, `Expired`, `Cancelled`, or `Abandoned` when the execution that owned it ended or was lost. A request answered elsewhere, such as by a policy or another client, closes too, so remove its buttons when it arrives. `ResponderId` is who answered, when it is known.

`channel.GetPendingRequests()` lists the requests still pending in the channel's scope, as `ChannelPendingRequest(RequestId, Snapshot, Prompt)`. `Prompt` is the same prompt a `Request` output carries, or null when no prompter knows the request. `Snapshot.Request` is the request event. An adapter that attaches or resumes after a request was raised can show the request and answer it from there:

```csharp
foreach (var pending in channel.GetPendingRequests())
{
    if (pending.Prompt is { Answerable: true } prompt)
        await platform.ShowButtonsAsync(pending.RequestId, prompt);
}
```

### Describe A Package's Requests

A package adds an `IChannelRequestPrompter` from its runtime feature:

```csharp
// RefundApprovalRequestEvent and RefundApprovalResponseEvent are the package's own request and response events.
internal sealed class RefundPrompter : IChannelRequestPrompter
{
    public ChannelRequestPrompt? CreatePrompt(IAgentRequestEvent request) =>
        request is RefundApprovalRequestEvent refund
            ? new ChannelRequestPrompt(
                $"Refund {refund.Amount:C}",
                refund.Reason,
                [
                    new ChannelRequestChoice("approve", "Approve", ChannelRequestChoiceKind.Approve),
                    new ChannelRequestChoice("reject", "Reject", ChannelRequestChoiceKind.Deny)
                ],
                [],
                Answerable: true)
            {
                CreateChoiceResponse = choiceId => new RefundApprovalResponseEvent(refund.RequestId, choiceId == "approve")
            }
            : null;
}
```

```csharp
public ValueTask OnBuildingAsync(AgentRuntimeFeatureContext context, CancellationToken cancellationToken)
{
    context.AddRequestPrompt(new RefundPrompter());
    return ValueTask.CompletedTask;
}
```

Return null for types the prompter does not know. A prompter added later is asked first, so a package can describe a core request type its own way.

## Interrupt A Turn

```csharp
var result = await channel.InterruptAsync($"barge:{callId}:{utteranceId}", reason: "caller spoke");
```

`InterruptAsync` cancels the turn running on the conversation thread, the thread `ResolveAsync(null)` chooses, or the turn you name with `threadExecutionId`. It returns `AgentInputResult.Control` with the disposition and the turn: `Accepted` when it was cancelled, `NoActiveExecution` when nothing ran, `ActiveExecutionMismatch` when another turn runs than the one named. Readers get `TurnFinished` with `Cancelled`.

Give each interrupt its own ID and reuse it on a retry. A repeat answers with the first result and cancels nothing new; without a target, the first call records the turn it found, so a repeat never cancels a turn that started later.

## Write To The Conversation Without A Model Call

`SayAsync` writes an assistant message to the conversation thread, such as an announcement:

```csharp
await channel.SayAsync("We are back online.");
```

It goes to the thread `ResolveAsync(null)` chooses, written by the binding's agent, or the default agent for other bindings. It waits behind any running turn and returns when the message is committed. Readers get it as conversation text.

Inside a run of the channel, use `context.Channel.SayAsync` instead: it is staged in the running execution, while `channel.SayAsync` would wait for that run to end.

`ReplaceMessageAsync` replaces the text of an assistant message already written, such as the part of a spoken reply the caller actually heard:

```csharp
await channel.ReplaceMessageAsync(messageId, heardText, reason: "heard");
```

The model sees the new text on the next turn, and readers get `TextReplaced`. It waits behind any running turn. A message that is not on the conversation thread throws `ThreadMessageNotFoundException`.

## Related Pages

- [Runtime Channels](overview.md)
- [Render An Event Stream](../sessions-and-streaming/render-an-event-stream.md)
- [Bidirectional Events](../events/bidirectional-events.md)
