# Runtime Channels

A channel connects one conversation that something outside your application starts, such as a Slack thread or a phone call, to the runtime. The platform's own key finds the conversation, so each message continues it, also after a restart.

Use a channel when you write an adapter for a platform. An application that owns its conversations, such as a web UI or a TUI, creates sessions and threads itself and needs no channel.

Reading output, answering requests and interrupting a turn are in [Channel Output And Requests](output-and-requests.md).

## What A Channel Is

A `ChannelKey` is the conversation's identity on its platform: a kind, such as `slack` or `call`, and the platform's value, such as `T123/C123/1712.55`. It is never an HPD thread ID.

The runtime maps each key to a scope, where the conversation lives:

| Scope | Opened with | Input goes to | Output and requests come from |
| --- | --- | --- | --- |
| `ChannelScope.Session` | `GetOrOpenAsync` | The binding's thread of the session, the session's first thread by default | Every thread of the session |
| `ChannelScope.Thread` | `AttachAsync` | The attached thread, always | The attached thread and the threads beneath it |

A session or thread belongs to at most one channel. A session holds either one session-scope channel or thread-scope channels, one per thread, never both: a session channel reads every thread, so it would repeat a thread channel's output. The channel store refuses a key that breaks either rule with `ChannelScopeInUseException` (code `channel_session_in_use`). The exception's `Holder` and `HolderScope` name the key in the way and what it holds.

A channel stores nothing in its session or threads. The key's scope is in the runtime's channel store, and who answers is chosen in code on every send.

## Open A Channel And Send To It

```csharp
using HPD.Agent;
using HPD.Agent.Channels;

var channel = await runtime.Channels.GetOrOpenAsync(
    new ChannelKey("slack", $"{teamId}/{channelId}/{threadTs}"),
    new ChannelOptions { Binding = new ChannelBinding.Agent("support") });

var admission = await channel.SendAsync(new ChannelInput
{
    Sender = new ChannelParticipant(userId, userName),
    Text = text,
    ClientInputId = $"slack:{eventId}"
});
```

The first open of a key creates a session and stores the key. Later opens, in this process or after a restart, find the stored session. Concurrent first opens of one key open one channel and create one session. An open channel is returned as is; `runtime.Channels.TryGet(key, out var channel)` finds it and `runtime.Channels.Open` lists every open channel.

`ChannelOptions`:

| Option | Read | Default |
| --- | --- | --- |
| `Session` | On the key's first open only: returns the session to use, or null for a new one | A new session |
| `Binding` | On every send of the open channel: who answers | The runtime's default agent on the session's first thread |
| `Route` | On every send of the open channel, instead of `Binding`: chooses who answers | None |
| `WhenBusy` | On every send: what an input does when its thread is busy | The answering agent's `AgentConfig.WhenBusy` |
| `Persist` | On close: true keeps the key, false removes it so the next open starts a new session | `true` |

An open channel keeps the options it was opened with until it closes. Options passed to `GetOrOpenAsync` for a key that is already open are ignored.

`Session` lets a conversation continue an earlier one, such as a caller's previous calls:

```csharp
new ChannelOptions
{
    Session = async key => (await crm.FindByPhoneAsync(key.Value))?.SessionId
}
```

A session that does not exist is refused with `InvalidOperationException`, and a session another key holds with `ChannelScopeInUseException`.

`ChannelInput`:

| Member | Meaning |
| --- | --- |
| `Sender` | Required. `ChannelParticipant(Id, DisplayName, Claims)`. The ID and display name are stored on the user message as its author. `Claims`, such as `verified`, are not stored. |
| `Text`, `Contents` | The message. At least one is required. `Contents` holds attachments the adapter already downloaded. |
| `ClientInputId` | Makes a resend safe: an input that repeats one is admitted as `AgentAdmission.Duplicate` and does not run. Use the platform's event ID. |
| `MessageId` | The user message's ID, for an adapter that shows the message before it is admitted. A `MessageId` already on the thread is refused with `ThreadMessageExistsException`. |
| `WhenBusy` | This input's busy behavior, instead of `ChannelOptions.WhenBusy`. |

`SendAsync` returns as soon as the input is admitted, with the same `AgentAdmission` a run reports: `Started`, `Queued`, `Joined`, `Interrupted`, `Rejected`, `Duplicate` or `NoExecution`. See [Thread Execution Lifecycle](../sessions-and-streaming/thread-execution-lifecycle.md). Its cancellation token withdraws the input only while it waits to be admitted; an admitted turn runs on. Read the reply from the channel's output.

### Attach To A Thread Your Application Owns

```csharp
var session = await runtime.CreateSessionAsync();
var ticket = await runtime.CreateThreadAsync(session.SessionId, "support-ticket-42");

var channel = await runtime.Channels.AttachAsync(
    new ChannelKey("slack", conversationKey),
    ticket.Key,
    new ChannelOptions { Binding = new ChannelBinding.Agent("support") });
```

The thread must exist. Input always goes to that thread; `Binding` or `Route` chooses only the agent, and an agent binding's `ThreadId` is ignored. Package bindings, such as a workflow, are refused with `NotSupportedException`. A key already stored with another scope is refused with `InvalidOperationException`.

## Choose Who Answers

| Binding | What happens to an input |
| --- | --- |
| `ChannelBinding.Agent(agentId, threadId = null)` | A turn of that agent on the thread of the channel's session, created when it is missing. A null `threadId` answers on the session's first thread. |
| `ChannelBinding.None()` | Nothing runs and nothing is written; output sent without an input goes to the session's first thread. `SendAsync` returns `AgentAdmission.NoExecution`. Use it while a call waits or plays a menu. |
| `WorkflowBinding(workflowId, threadId = null)` | A workflow answers, on the session's first thread when `threadId` is null. See [Answer With A Workflow](#answer-with-a-workflow). |
| No binding and no route | The runtime's default agent, registered with `AddAgent(id, config, isDefault: true)`, on the session's first thread. Without a default agent the send throws `InvalidOperationException`. |

### Route By Lookup

`Route` is a function that returns a binding. It runs on every send, so cache a slow lookup:

```csharp
new ChannelOptions
{
    Route = async route =>
        (await crm.FindByPhoneAsync(route.Key.Value))?.IsVip == true
            ? new ChannelBinding.Agent("vip-support")
            : new ChannelBinding.Agent("support")
}
```

`ChannelRouteContext` carries the `Key`, the `Scope` and the `Input`. `Input` is null for output sent without an input, such as a greeting. Return `ChannelBinding.None()` for an input nobody answers; returning null throws.

Several agents can answer one conversation on its thread, input by input. An agent that needs another agent's skills calls it as a subagent, as it would without a channel.

### Check Who Would Answer

`ResolveAsync(input)` runs the same choice without sending and returns `ChannelResolution(Binding, Thread)`. Pass null to resolve as for output with no input. Nothing is stored or created.

```csharp
var resolution = await channel.ResolveAsync(null);
if (resolution.Binding is ChannelBinding.Agent agent)
{
    var definition = await runtime.Agents.GetAsync(agent.AgentId);
}
```

### Answer With A Workflow

```csharp
using HPD.Agent.Workflows;

var channel = await runtime.Channels.GetOrOpenAsync(
    new ChannelKey("slack", conversationKey),
    new ChannelOptions { Binding = new WorkflowBinding("triage") });
```

Each input is one turn of the conversation thread: the input is written as a user message, the workflow runs with its text, and the run's `Output` is written as the reply, with no model call. Readers see `TurnStarted`, the reply and `TurnFinished`, as for an agent; the nodes' turns arrive as `Other`. A failed run ends the turn with `TurnFailed` whose `SafeCode` is `WorkflowRunFailedException`. Interrupting the turn, closing the channel with `cancelTurnsAfter`, or disposing the runtime cancels the run. A node that needs approval raises a request with Approve and Reject choices.

The turn runs as the runtime's default agent. The runtime needs the workflow feature before the channel sends: register a workflow with `AddWorkflow` or a store with `WithWorkflowStore`. A channel attached to a thread refuses workflow bindings. See [Run A Workflow](../workflows/running.md).

### Add A Binding Kind To A Package

A package defines a binding as a record that derives from `ChannelBinding`, and runs it with an `IChannelBindingHandler` that its runtime feature registers:

```csharp
public sealed record TicketBinding(string Queue, string? ThreadId = null) : ChannelBinding;

internal sealed class TicketBindingHandler : IChannelBindingHandler
{
    public bool CanHandle(ChannelBinding binding) => binding is TicketBinding;

    public string? GetThreadId(ChannelBinding binding) => ((TicketBinding)binding).ThreadId;

    public ValueTask<AgentAdmission> SendAsync(
        ChannelBinding binding,
        ChannelSendContext context,
        CancellationToken cancellationToken) =>
        context.RunAsync(
            new UserMessagesInputEvent
            {
                SessionId = context.SessionId,
                ThreadId = context.ThreadId,
                AgentId = ((TicketBinding)binding).Queue,
                Messages = [context.Input.ToUserMessage()],
                ClientInputId = context.Input.ClientInputId
            },
            cancellationToken);
}

internal sealed class TicketFeature : IAgentRuntimeFeature
{
    public ValueTask OnBuildingAsync(AgentRuntimeFeatureContext context, CancellationToken cancellationToken)
    {
        context.AddChannelBinding(new TicketBindingHandler());
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
```

The package's builder extension adds the feature with `builder.GetOrAddFeature(() => new TicketFeature())`.

`GetThreadId` names the thread the binding answers on, which `ResolveAsync`, `SayAsync` and `ReplaceMessageAsync` use; null answers on the session's first thread. `ChannelSendContext.ThreadId` carries the thread the runtime resolved: the binding's thread, the first thread when the binding names none, or the attached thread in thread scope. `ChannelSendContext.RunAsync(input)` runs the input as the channel's run: with the channel's labels and busy behavior (`context.RunOptions`), on a thread of the channel's session created when missing, and tracked, so closing the channel can cancel it. The input must name the channel's session (`context.SessionId`) and a thread. `ChannelInput.ToUserMessage()` builds the user message with the sender as its author.

An input the runtime refuses, such as a repeated `MessageId`, throws to the caller and leaves the channel open. Any other exception from the handler ends the channel. Handlers are asked in the order they were added; a binding no handler runs throws `InvalidOperationException`.

## Change Who Answers Existing Conversations

Who answers is never stored, so changing `Binding` or `Route` in code changes who answers an existing conversation. A channel reads the options it was opened with, so the change applies when the key is next opened: after the channel closes, or after a restart. The conversation stays in its session, and the new agent sees its history.

A `Route` that reads current data, such as a CRM record, changes who answers on the next send, without reopening.

`Session` and `OnChannelOpenedAsync` apply only when a key is first stored. To move a key to a new session, close its channel, remove the key from the channel store, and open it again:

```csharp
if (runtime.Channels.TryGet(key, out var open))
    await open.CloseAsync("moving to a new session");

await runtime.ChannelStore.RemoveAsync(key);

var channel = await runtime.Channels.GetOrOpenAsync(key, new ChannelOptions
{
    Session = _ => ValueTask.FromResult<string?>(newSessionId)
});
```

`RemoveAsync` removes the key with its aliases and checkpoint; called on an alias, it removes only the alias. `runtime.ChannelStore.GetKeyAsync(alias)` finds the key an alias stands for. The old session is not deleted, and it is free for another key. The next open stores the key again, so `OnChannelOpenedAsync` runs again.

## Greet A New Conversation

Shared middleware gets `OnChannelOpenedAsync` once per key: when the key is first stored, by `GetOrOpenAsync` or `AttachAsync`, before any input is admitted.

```csharp
using HPD.Agent.Middleware;

public sealed class Greeting : IAgentMiddleware
{
    public async Task OnChannelOpenedAsync(ChannelOpenedContext context, CancellationToken cancellationToken)
    {
        if (context.Channel.Key.Kind == "slack")
            await context.SayAsync("Hi! I'm the support assistant.", cancellationToken);
    }
}
```

```csharp
var runtime = await new AgentRuntimeBuilder()
    .WithMiddleware(new Greeting())
    .AddAgent("support", support, isDefault: true)
    .BuildAsync();
```

`ChannelOpenedContext` has the `Channel` (key, scope and capabilities; `Sender` is null), the runtime's `Services`, and `SayAsync`, which writes an assistant message to the conversation thread without a model call. Readers get the greeting as ordinary conversation text.

- It does not run when a stored key reopens or the runtime restarts. It runs again only when the key was removed: by closing a `Persist = false` channel, or by `ChannelStore.RemoveAsync`.
- Only the runtime's shared middleware (`AgentRuntimeBuilder.WithMiddleware`) gets it, in registration order. An agent's own middleware does not: no agent has been chosen yet.
- `GetOrOpenAsync` returns without waiting for it. `SendAsync` on the new channel waits for it, up to `AgentRuntimeBuilder.WithChannelOpenedTimeout` (5 seconds by default); then the input proceeds while the hook keeps running. `TimeSpan.Zero` never holds input, and `Timeout.InfiniteTimeSpan` always waits. Closing the channel releases held input with `ObjectDisposedException`.
- Only `SendAsync` waits. A `SayAsync` or `ReplaceMessageAsync` your adapter calls on the channel while the hook runs can land before the greeting.
- A hook that throws reaches `OnErrorAsync` with `ErrorSource.Channel` (`context.IsChannelError`) and is logged. The next middleware's hook still runs, and the channel proceeds.
- Disposing the runtime waits for running hooks, up to the channel drain time, then cancels their token.

## Use The Channel In Tools And Middleware

`context.Channel` is the channel the run answers. It is on every hook context, `BeforeInputContext`, `AfterInputContext` and `FunctionExecutionContext`.

```csharp
[AIFunction(Description = "Transfers the caller to a person.")]
public async Task<string> TransferToPerson(
    FunctionExecutionContext context,
    CancellationToken cancellationToken = default)
{
    if (context.Channel is not { } channel || channel.GetCapability<ICallTransfer>() is not { } call)
        return "There is no live call to transfer.";

    await channel.SayAsync($"Transferring you now, {channel.Sender?.DisplayName}.", cancellationToken);
    await call.TransferAsync("sip:support-queue@pbx.example.com", cancellationToken);
    return "Transferred.";
}
```

`IChannelContext`:

| Member | Meaning |
| --- | --- |
| `Key`, `Scope` | The channel's key and scope. |
| `Sender` | Who sent the input the run answers, with its `Claims`. Null for output without an input, such as a greeting. |
| `GetCapability<T>()` | A capability the adapter added, or null. |
| `SayAsync(text)` | Adds an assistant message without a model call. Inside a run it is staged in the running execution. |

`context.Channel` is null for a run no channel started, such as a plain `RunAsync`, a test or a scheduled job, so the same tool works everywhere. It is also null once the channel has closed. A subagent run during a channel turn sees the same channel, sender and capabilities. The agent runs of a workflow's nodes do not: there it is null, although those runs carry the channel's labels.

### Give Tools A Capability

Actions that belong to one kind of channel, such as transferring a call, are capabilities. The adapter adds them while it serves the channel:

```csharp
// ICallTransfer is your adapter's own interface; SipCallTransfer implements it for one call.
using var transfer = channel.AddCapability<ICallTransfer>(new SipCallTransfer(call));
```

`GetCapability<T>()` returns it until the handle is disposed. A channel holds one capability per type; adding a second throws `InvalidOperationException`. `channel.Context` is the same view for code outside a run, with a null `Sender`.

## Close A Channel

```csharp
await channel.CloseAsync("call ended", cancelTurnsAfter: TimeSpan.Zero);
```

Closing removes the channel from `runtime.Channels.Open`, refuses further use with `ObjectDisposedException` naming the reason, and ends every `ReadOutputAsync`. `cancelTurnsAfter` applies to the turns this channel started that have not ended:

| `cancelTurnsAfter` | Turns |
| --- | --- |
| `null` (default) | Keep running with their pending requests, as a bot wants. |
| `TimeSpan.Zero` | Cancelled now, as a call that hung up wants. |
| Any other value | Run that long, then those still running are cancelled. |

A cancelled turn's output up to then is written to history, and the reason is recorded on it. Turns started otherwise, such as with `runtime.RunAsync`, are left alone. `CloseAsync` returns, and `Completion` completes, once the turns it cancels have ended. Closing again waits for the first close. `DisposeAsync` closes with the reason `disposed`.

With `Persist = false` the key is removed with its aliases and checkpoint, so the next open starts a new session.

The next `GetOrOpenAsync` of the key opens a new channel on the stored scope.

### Faults

A failed turn is not a fault: readers get `TurnFailed` and the channel stays open. A fault in a package binding's handler, or in reading the channel's output, ends the channel: it leaves `Open`, every reader throws the fault, and `Completion` faults with it. Running turns keep running. Open the key again for a new channel.

### Runtime Shutdown

Disposing the runtime closes every open channel. Their turns run for the longest `GracefulDrainTimeout` (`AgentConfig.Shutdown`) of the agents the runtime built, then those still running are cancelled.

## Keep Conversations Across Restarts

The channel store keeps three things per key, outside the session: the scope, the aliases, and one checkpoint. The default store is in memory, so after a restart a key starts a new session. Configure a durable store on the builder:

```csharp
var runtime = await new AgentRuntimeBuilder()
    .WithSessionStore(sessionStore)
    .WithChannelStore("./data/channels")
    .AddAgent("support", support, isDefault: true)
    .BuildAsync();
```

| Store | Register |
| --- | --- |
| In memory (`InMemoryChannelStore`) | The default. |
| Files (`FileChannelStore`) | `WithChannelStore(path)`. Several processes may share the directory. |
| HPD Base | `services.AddHpdBaseChannelStore()` from `HPD-Agent.Stores.HpdBase`. Every process that shares the HPD Base store keeps the same rules. |
| Your own `IChannelStore` | `WithChannelStore(store)`. |

Without `WithChannelStore`, the runtime uses an `IChannelStore` registered in its services, then the in-memory store.

`runtime.ChannelStore` is the store the runtime uses. Adapters use it to save checkpoints (see [Resume After A Restart](output-and-requests.md#resume-after-a-restart)), add aliases and remove keys.

### Add An Alias

When a platform renames a conversation, add the new key as an alias of the stored one:

```csharp
await runtime.ChannelStore.AddAliasAsync(new ChannelKey("slack", renamedKey), originalKey);
```

Opening the alias opens the same channel. Reading and writing a checkpoint through an alias uses the key's checkpoint. The key must be stored, and an alias cannot be a key or another key's alias.

## Find A Channel's Runs In Events

Every run a channel starts carries two labels, `ChannelLabels.Kind` (`channel.kind`, such as `slack`) and `ChannelLabels.Key` (`channel.key`, the whole key as `kind:value`). So do its `SayAsync` and `ReplaceMessageAsync` writes, the follow-up turns that answer a channel's messages, its subagents' runs, and the node runs of a workflow it starts. Every event of those runs carries them, and a tool reads them from `FunctionExecutionContext.Labels`.

## Settings By Task

| Task | Use |
| --- | --- |
| Change who answers | `ChannelOptions.Binding`; applies when the key is next opened |
| Route by lookup | `ChannelOptions.Route`; runs on every send |
| Answer with a workflow | `WorkflowBinding` |
| Change busy handling | `ChannelInput.WhenBusy`, `ChannelOptions.WhenBusy`, or the agent's `AgentConfig.WhenBusy` |
| Continue an earlier session | `ChannelOptions.Session`; first open only |
| Start a new session every time | `ChannelOptions.Persist = false` |
| Keep conversations across restarts | `WithChannelStore(path)` or `AddHpdBaseChannelStore()` |
| Resume reading after a restart | `ChannelStore.SetCheckpointAsync` and `GetCheckpointAsync` |
| Greet a new conversation | `OnChannelOpenedAsync` in shared middleware; `WithChannelOpenedTimeout` |
| Move existing conversations to new sessions | `CloseAsync`, then `ChannelStore.RemoveAsync(key)` |
| Give tools a platform action | `AgentChannel.AddCapability<T>` |
| Describe a package's requests | `AgentRuntimeFeatureContext.AddRequestPrompt` |
| Add a binding kind | `AgentRuntimeFeatureContext.AddChannelBinding` |

## Related Pages

- [Channel Output And Requests](output-and-requests.md)
- [Thread Execution Lifecycle](../sessions-and-streaming/thread-execution-lifecycle.md)
- [Render An Event Stream](../sessions-and-streaming/render-an-event-stream.md)
- [Middleware Overview](../middleware/overview.md)
- [Run A Workflow](../workflows/running.md)
