# Composition

An HPD agent terminal app is assembled from HPD-TUI parts and a few calls from `HPD-Agent.TUI`. This page covers the choices you make when you put them together. The sample app (`samples/HPD-Agent.TUI.Sample`) is the worked example; copy what you need.

## What is yours and what is the framework's

| Part | Owner |
| --- | --- |
| Components, layout, prompt, dialogs, flows, commands, pages, transcript view, Markdown | HPD-TUI |
| Following a thread, drawing it as transcript rows, asking requests, writing back | `HPD-Agent.TUI` |
| Header, status line, key choices, which commands exist, session and agent browsers, model picker, session titles | Your app (the sample has one of each) |
| Agent definition, tools, permissions, session store, compaction policy | The runtime |

Nothing in the sample is a framework API. If it does not fit, change it.

## Transcript options

`MapTranscript` takes `AgentTranscriptOptions`:

```csharp
var mapping = thread.MapTranscript(transcript, new AgentTranscriptOptions
{
    Work = WorkDisplay.Collapsed,
    ShowReasoning = false,
    ReasoningTitle = "Thinking",
    ShowRequests = true,
    Markdown = new MarkdownStreamOptions { IncompleteLines = MarkdownIncompleteLinePolicy.CompleteLineWithLiteralTail },
    ToolCell = call => call.Name == "Noisy" ? null : new ToolCallCell(call)
});
```

| Option | Default | Meaning |
| --- | --- | --- |
| `Work` | `Grouped` | How a turn's work (reasoning, drafts, tool calls) is shown. |
| `ShowReasoning` | `true` | Whether reasoning is shown. |
| `ReasoningTitle` | `Thinking` | The muted title above reasoning. |
| `ShowRequests` | `true` | Whether a request leaves a marker row: what it asked, then how it was answered. |
| `Markdown` | defaults | `MarkdownStreamOptions` for assistant and reasoning streams. |
| `ToolCell` | none | Makes the cell for a tool call shown on its own row; return `null` to hide the call. |
| `Item<T>(...)` | none | Shows extension rows. See [Extensions](./extensions.md). |

`WorkDisplay`:

- `Expanded`: every part on its own row, each reasoning, draft and tool call.
- `Grouped`: reasoning and drafts on their own rows, and each run of consecutive tool calls as one row that grows in place ("Used 3 tools").
- `Collapsed`: one row per turn summing up its work, then the reply. Extension rows are folded away with the rest of the turn's work.

Hidden messages are not shown, nor tool calls an extension claimed. Subagent rows are indented by their depth. When the thread is switched or its history is compacted, the transcript is cleared and drawn again. The AskUser tool call is shown as its questions and the answer, as plain text.

Draw the transcript with a view whose renderers include the agent cells:

```csharp
var transcriptView = new TranscriptView(transcript, new TranscriptRenderers().AddAgentCells());
```

`AddAgentCells` registers the renderers for `ToolCallCell` and `ToolGroupCell`. Add renderers for your own cell types, or replace one, with `renderers.Add<TCell>(...)`.

## Requests

`ShowRequestsWith` shows each pending permission, question and client-tool request as a dialog, in arrival order, and sends the answer to the thread that asked. Requests that were already waiting when the thread opened are shown too.

```csharp
var requests = thread.ShowRequestsWith(dialogs, new AgentRequestOptions
{
    Presentation = DialogPresentation.Inline,
    PermissionTitle = request => $"Allow {request.SourceName}?"
});
```

- A permission is a choice among the request's options. `PermissionTitle` replaces the dialog text.
- A question is asked one step per question. Escape minimizes it: it stays pending and appears in `requests.Minimized`. `await requests.ReopenAsync(id)` shows it again (the sample's `/questions`).
- A client tool request runs the handler you register with `requests.ClientTool(name, run)`; without one the call is declined as unavailable.
- A request that is answered elsewhere or ends closes its dialog.

To replace how one kind of request is shown, register a handler in the same dispatcher turn as `ShowRequestsWith`:

```csharp
requests.Handle<PermissionRequestEvent>(async (request, context, cancellationToken) =>
{
    var pick = await context.Dialogs.SelectAsync(
        "Permission", request.Choices, choice => choice.Label,
        cancellationToken: cancellationToken);
    if (!pick.IsSubmitted)
    {
        context.Minimize();
        return null;
    }
    return new PermissionResponseEvent(request.RequestId, request.SourceName, pick.Value!.Id);
});
```

Return the answer, or `null` to leave the request pending.

The dialog service itself is HPD-TUI's: `DialogService` with `SelectAsync`, `ConfirmAsync`, `InputAsync`, multi-step flows with Back (`RunStepsAsync`), shown inline above the prompt or as overlays. The sample's app places `Dialogs.InlineDialogs` between the transcript and the prompt.

## Commands, shortcuts and pages

Commands are `CommandDescriptor` objects on a `CommandModel`. The prompt completes `/` commands and their arguments from it, and a `CommandRouter` runs them.

```csharp
var commands = new CommandModel();
var router = new CommandRouter(commands, ready: false);

commands.Register(new CommandDescriptor("compact", (_, _) => new ValueTask(thread.Actions.CompactAsync()))
{
    Description = "Summarise the thread to save context",
    Category = "Chat",
    Order = 12
});
commands.Bind(new KeyGesture(KeyCode.Tab, KeyModifiers.Ctrl), "compact");

app.ShortcutHandler = key => router.TryHandleKey(key);
app.Started += router.MarkReady;
```

- A command can be asynchronous, take arguments (`ArgumentHint`, `CompleteArgumentsAsync`), and be ordered with `Order`.
- Commands run through `router.ExecuteAsync(line)` wait in the router until `MarkReady`, so a command typed before the first frame is not lost.
- Key bindings are `commands.Bind(gesture, commandName)`, run by `router.TryHandleKey` from `app.ShortcutHandler`.
- Pages are components your app shows in place of home. `PageNavigation` keeps the back stack (`GoTo(pageId)`, `Back()`, `Home()`); your layout decides what each page id shows. The coding TUI's pages and `/debug` and `/lsp` commands use it; the sample uses dialogs instead.

The sample binds Esc through the prompt controller: `Canceled` cancels the running turn when the thread is busy.

```csharp
if (thread.Projection.Activity.IsBusy)
    _ = thread.Actions.CancelAsync();
```

## Running turns

`thread.Projection.Activity` tells a status line what the agent is doing (`Idle`, `Working`, `Requesting`, `Failed`, `Cancelled`) and whether text or reasoning is streaming. Enter is not disabled while a turn runs: `SubmitAsync` adds the message to the running turn. If a request is waiting, the submit fails with `RequestPending` until you answer it. These are app decisions; an app can block the prompt while `Activity.IsBusy` instead.

## Run configuration and the model

Settings for runs go through `thread.Actions`, not through the prompt:

```csharp
thread.Actions.RunConfig = new AgentRunConfig().WithProvider(provider, model);
```

`RunConfig` is layered under whatever you pass to a single `SubmitAsync` call, with `AgentRunConfig.Layer`, for every later message. Setting it to `null` goes back to the agent's own model.

The `/model` command in the sample is a feature of the sample, not the framework: it asks for a provider, then a model (from the models.dev catalog in `direct` mode, or from the server's providers in `connect` mode), then sets `RunConfig`. Copy `Commands/ModelPicker.cs` and `Providers/` if you want it. The header shows the choice; the agent's own model shows until one is picked.

## Related

- [Terminal UI overview](./overview.md)
- [Local runtime](./local-runtime.md)
- [Hosted runtime](./hosted-runtime.md)
- [Extensions](./extensions.md)
- [Coding TUI](../harnesses/coding-tui.md)
