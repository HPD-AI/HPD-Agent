# Custom Bot Adapters And Source Generation

A bot adapter connects one platform to the hosted runtime through [runtime channels](../channels/overview.md). The adapter owns the platform: transport, verification, payloads, keys and the platform's messages. `BotChannels` in `HPD-Agent.Bots.Abstractions` owns the rest: opening each conversation's channel, sending messages, reading output, reply targets, edit throttling, checkpoints and answering requests. The source generator adds dispatch, registration and webhook mapping. How the result behaves for users is in the [Bots Overview](overview.md).

Add both packages:

```bash
dotnet add package HPD-Agent.Bots.Abstractions --version 1.0.0
dotnet add package HPD-Agent.Bots.AspNetCore --version 1.0.0
```

The generated registry references the ASP.NET Core bridge even when a custom host drives the adapter through a non-HTTP transport.

## Shape Of An Adapter

```csharp
using HPD.Agent.Bots;
using HPD.Agent.Bots.Streaming;
using HPD.Agent.Channels;
using Microsoft.Extensions.Options;

[HpdBot("contoso")]
[HpdStreaming(StreamingStrategy.PostAndEdit, EditIntervalMs = 1000)]
public sealed partial class ContosoBot : IBotChannelRenderer, IAsyncDisposable
{
    private readonly ContosoApi _api;

    public ContosoBot(
        IOptions<ContosoBotConfig> options,
        HPDAgentHost host,
        ContosoApi api,
        IOptionsMonitor<BotStreamingOptions>? streaming = null)
    {
        _api = api;
        Channels = new BotChannels(host, "contoso", this, options.Value, streaming?.Get("contoso"));
    }

    public BotChannels Channels { get; }

    public ValueTask DisposeAsync() => Channels.DisposeAsync();

    // Event handlers, renderer methods and the request handler follow.
}

public sealed class ContosoBotConfig : BotChannelConfig
{
    public string ApiToken { get; set; } = "";
}
```

- The `{ClassName}Config` type is required by the generated registration: for `ContosoBot`, `ContosoBotConfig` in the same namespace. Derive it from `BotChannelConfig`, which gives users `Binding`, `Route`, `Session`, `WhenBusy` and `IdleTimeout` (see [Who Answers](overview.md#who-answers)).
- Create one `BotChannels` per bot, with the conversation kind your keys use, the bot as its renderer, the config, and the bot's named `BotStreamingOptions`. Dispose it with the bot.
- The generated registration registers the bot as a singleton. A bot that is only `IAsyncDisposable` must be disposed by an `await using` provider, as ASP.NET Core does.

## Receive A Message

A handler acknowledges the platform at once and sends the message after the response with `BotChannels.Enqueue`, which runs each conversation's work in order:

```csharp
[HpdBotEventHandler("message.created")]
private Task<BotAdapterResponse> HandleMessageAsync(BotRequestContext context, ContosoMessage message)
{
    var key = new ChannelKey("contoso", $"{message.WorkspaceId}:{message.ConversationId}");

    Channels.Enqueue(key, async cancellationToken =>
    {
        var input = new ChannelInput
        {
            Text = message.Text,
            Sender = new ChannelParticipant(message.UserId, message.UserName),
            ClientInputId = $"contoso:{message.ConversationId}:{message.Id}",
        };
        await Channels.SendAsync(key, input, replyTarget: message.ReplyToken, cancellationToken);
    });

    return Task.FromResult(BotAdapterResponse.Ok());
}
```

- **Key.** One `ChannelKey` per platform conversation; its kind must be the kind `BotChannels` was created with. The runtime keeps each key's session, so the conversation continues there after a restart.
- **`ClientInputId`.** Make it from the platform's message ID. A message delivered twice, or as two events, is admitted once; the second send returns `AgentAdmission.Duplicate`.
- **Reply target.** Pass where a turn this message starts should reply, in your own encoding, such as an interaction token or a message to reply to; null when the conversation itself is the target. A turn replies to the first input it answers, so a message that joins a running turn is acknowledged instead.
- **Attachments.** Download them in the enqueued work and add them to `ChannelInput.Contents`.

`SendAsync` shows the admission itself: a joined or queued message gets `AcknowledgeAsync`, a refused one `RenderRejectedAsync`.

## Show The Output

`BotChannels` reads each open conversation's output and calls the renderer, one call at a time per conversation:

| Method | Called when | Do |
| --- | --- | --- |
| `StartTurnAsync(turn)` | A turn started. | For a live turn, post a placeholder with a stop control and set `turn.Placeholder`. |
| `UpdateTextAsync(turn, text)` | Text streamed, throttled to the edit interval. | Post or take `turn.TakePlaceholder()` on the first call and set `text.Handle`; edit it after. |
| `CompleteTextAsync(turn, text)` | A message completed, or was replaced. | Show the whole text, posting it when `text.Handle` is null. |
| `FinishTurnAsync(turn, end)` | The turn ended. | Remove the stop control; say when there was no reply, it was stopped or it failed. |
| `PostCardAsync(key, turn, card)` | A `CardContentEvent` arrived. | Post it as a new message; it already comes after the text that was streaming. |
| `RenderRequestAsync(request)` | A request waits for an answer. | Generated from your `[HpdPermissionHandler]` method (below). |
| `CloseRequestAsync(closed)` | A shown request closed. | Remove its answer controls and say who answered, or that it expired. |
| `AcknowledgeAsync(inbound, admission)` | A message joined or queued. | React to it, or similar. |
| `RenderRejectedAsync(inbound, rejected)` | A message was refused. | Tell its sender the agent is busy. |

`BotTurn` carries the turn's `ReplyTarget`, `Inputs`, `ThreadExecutionId`, `Placeholder`, its `Messages`, and a `State` slot for your own per-turn state. The placeholder is kept in the conversation's checkpoint, so a turn that was running when the bot stopped finishes in the same placeholder after a restart. A turn read back from history (`IsLive` false) gets no `UpdateTextAsync` and should post no placeholder.

An exception from a renderer method is logged and the conversation goes on.

The stop control calls `InterruptAsync`:

```csharp
await Channels.InterruptAsync(key, interruptId: click.Id, threadExecutionId: turnExecutionId, reason: "contoso:stop");
```

## Requests

Mark one method with `[HpdPermissionHandler]`. The generator implements `IBotChannelRenderer.RenderRequestAsync` with it, so do not implement that member yourself:

```csharp
[HpdPermissionHandler]
private async ValueTask<string?> RenderRequestCoreAsync(BotRequest request, CancellationToken cancellationToken)
{
    var prompt = request.Prompt;
    var buttons = prompt is { Answerable: true }
        ? prompt.Choices.Select(choice => new ContosoButton(choice.Label, $"{request.RequestId}|{choice.Id}"))
        : [];
    return await _api.PostAsync(request.Key, request.ReplyTarget, prompt?.Text ?? "Waiting for an answer.", buttons, cancellationToken);
}
```

Show `BotRequest.Prompt`: its title, text, choices and questions. When a user picks a choice, answer with `Channels.RespondAsync(key, requestId, choiceId, by: userId)`; answers to its questions go to `Channels.AnswerAsync(key, requestId, answers, by: userId)`. Both return an `AgentRespondResult`; when it is not `Accepted`, the request was already answered or ended. A request with no prompt, or one that is not `Answerable`, is shown without controls. Return the platform message, which comes back in `CloseRequestAsync`. See [Channel Output And Requests](../channels/output-and-requests.md#answer-a-request).

The method must be `private` or `internal` and have exactly this signature (HPDA012), and a bot class has at most one (HPDA004).

## Streaming

`[HpdStreaming]` sets how streamed text is edited. The generated `Add{Name}Bot(...)` registers it as the named `BotStreamingOptions` for the bot's name:

| Attribute | `EditInterval` |
| --- | --- |
| `[HpdStreaming(StreamingStrategy.PostAndEdit)]` or `Native` | `EditIntervalMs`, 500 ms by default |
| `[HpdStreaming(StreamingStrategy.BufferAndPost)]` | Null: each message is shown once, complete |

Edits are throttled, not debounced: the first text at once, then at most one edit per interval, then the whole text on completion. Users change it with `services.Configure<BotStreamingOptions>("contoso", o => o.EditInterval = ...)`. `BotStreamThrottle` is public for adapters that throttle other updates the same way.

## Transport

Generated dispatch makes the partial adapter implement `IBotAdapter`:

```csharp
Task<BotAdapterResponse> HandleAsync(BotInboundEnvelope envelope, CancellationToken cancellationToken = default);
```

`Map{Name}Webhook(...)` is the ASP.NET bridge around it. Non-ASP.NET hosts, such as polling or socket workers, build a `BotInboundEnvelope` and call `HandleAsync(...)` directly.

Handlers are marked `[HpdBotEventHandler("event-type")]`, must be `private` or `internal`, accept `(BotRequestContext, Payload)` and return `Task<BotAdapterResponse>`. Payloads are records registered in a hand-written JSON context named for the adapter, such as `ContosoBotJsonContext`.

Use `[HpdHttpMethods("GET", "POST")]` to allow other methods on the generated route; the default is POST.

`[HpdBotPreDispatch]` marks code that runs before dispatch, such as signature checks and verification challenges; return a response to stop there or null to go on:

```csharp
[HpdBotPreDispatch]
private Task<BotAdapterResponse?> VerifyAsync(BotRequestContext ctx, byte[] bodyBytes) =>
    Task.FromResult<BotAdapterResponse?>(
        ctx.Header("x-contoso-signature") is null ? BotAdapterResponse.Status(401) : null);
```

`[HpdBotEnvelopeExtractor]` returns the event type and the bytes to dispatch:

```csharp
[HpdBotEnvelopeExtractor]
private (string? eventType, byte[] dispatchBytes) ExtractEnvelope(BotRequestContext ctx, byte[] bodyBytes) =>
    (ctx.Header("x-contoso-event"), bodyBytes);
```

`BotRequestContext` exposes the request through neutral helpers such as `Header(...)`, `QueryValue(...)`, `Method`, `Path` and `CancellationToken`, so the same adapter runs behind webhooks, polling, sockets or tests.

`[ThreadId("contoso:{WorkspaceId}:{ConversationId}")]` on a partial record generates formatting and parsing for a platform identifier, which can help build keys.

## Registration And Mapping

The generator emits, for a bot named `contoso`:

- `services.AddContosoBot(...)`: the config, the named `BotStreamingOptions`, the bot singleton, and the socket service when the config has the expected socket property.
- `endpoints.MapContosoWebhook(...)`: the webhook route.
- An assembly-local registry entry for `MapHPDBots()`.

`MapHPDBots()` (in `HPD.Agent.Bots.AspNetCore.EndpointMapping`) maps every registered `IBotRegistryProvider`. A generated registry alone is not enough unless a provider is also registered; `Map{Name}Webhook(...)` always works.

Platform packages add a hand-written overload of `Add{Name}Bot(...)` that calls the generated one and registers platform infrastructure: secret resolvers, HTTP clients, API clients, formatting, socket or polling services and registry providers.

## Diagnostics

| Id | Meaning |
| --- | --- |
| HPDA001 | The `[HpdBot]` class must be public. |
| HPDA002 | An `[HpdBotEventHandler]` method must be private or internal. |
| HPDA003 | `[HpdStreaming]` declared more than once. |
| HPDA004 | `[HpdPermissionHandler]` declared more than once in a class. |
| HPDA005 | Two adapters share an `[HpdBot]` name. |
| HPDA006 | An internal payload marker on a type that is not a record. |
| HPDA007 | A `[ThreadId]` format slot has no matching property. |
| HPDA008 | An `[HpdSocketTransport]` service does not extend `BotWebSocketService`. |
| HPDA009 | An `[HpdBotPreDispatch]` method has the wrong signature. |
| HPDA010 | An `[HpdBotEnvelopeExtractor]` method has the wrong signature. |
| HPDA011 | The `[HpdHttpMethods]` list is invalid. |
| HPDA012 | An `[HpdPermissionHandler]` method has the wrong signature, or its class does not implement `IBotChannelRenderer`. |

## Related Pages

- [Bots Overview](overview.md)
- [Runtime Channels](../channels/overview.md)
- [Channel Output And Requests](../channels/output-and-requests.md)
- [Slack Bots](slack.md), the adapter built this way
