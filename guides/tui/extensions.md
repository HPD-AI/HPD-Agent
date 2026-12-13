# Extensions

A thread extension is code that reads a thread's events and keeps state of its own, and optionally puts its own rows into the transcript. Use one when you want to show something the default transcript does not: a custom tool's result, a progress row that updates in place, a status page.

The coding TUI is built entirely from extensions, so it is the worked example at the end of this page.

## What an extension does

An extension is a class derived from `ThreadEventExtension<TState>`. The thread calls its `Reduce` method for every event it applies: live events, events read from history, and events read again after a reconnect. `Reduce` returns the new state and can do three things through the `ThreadEventContext`:

| Call | Effect |
| --- | --- |
| `context.Items.Upsert(id, payload)` | Add a row, or replace the payload of the row with that id. It keeps its place. |
| `context.Items.Remove(id)` | Remove the row. |
| `context.Claim(callId)` | Keep a tool call out of the default transcript, because the extension shows it with its own row. |

Writing the same id again updates the row in place, so replay and reconnect never duplicate it.

## Write the state and the payload

A payload is a plain record. It describes what the row shows, not how it looks.

```csharp
public sealed record DeployRow(string CallId, string Target, DeployStatus Status, string? Detail)
{
    public bool IsDone => Status != DeployStatus.Running;
}

public enum DeployStatus { Running, Succeeded, Failed }

public sealed class DeployState
{
    public Dictionary<string, DeployRow> Rows { get; } = new(StringComparer.Ordinal);

    public int Running => Rows.Values.Count(row => row.Status == DeployStatus.Running);
}
```

State may be immutable, with `Reduce` returning a new value, or mutable and changed in place. Mutable state must be created by a factory (`() => new DeployState()`), so a reset or a second thread starts from a fresh value.

## Write the reducer

```csharp
public sealed class DeployTracking : ThreadEventExtension<DeployState>
{
    public const string ExtensionKey = "acme.deploy";

    public DeployTracking() : base(ExtensionKey, () => new DeployState())
    {
    }

    public override bool Matches(AgentEvent @event) => @event switch
    {
        ToolCallStartEvent start => start.Name == "Deploy",
        ToolCallResultEvent result => result.Name is null or "Deploy",
        _ => false
    };

    public override DeployState Reduce(DeployState state, AgentEvent @event, ThreadEventContext context)
    {
        switch (@event)
        {
            case ToolCallStartEvent start:
                context.Claim(start.CallId);
                Write(state, context, new DeployRow(start.CallId, "…", DeployStatus.Running, null));
                break;

            case ToolCallResultEvent result when state.Rows.TryGetValue(result.CallId, out var row):
                context.Claim(result.CallId);
                Write(state, context, row with
                {
                    Status = result.Disposition.IsError() ? DeployStatus.Failed : DeployStatus.Succeeded,
                    Detail = result.Result.Text
                });
                break;
        }
        return state;
    }

    private static void Write(DeployState state, ThreadEventContext context, DeployRow row)
    {
        state.Rows[row.CallId] = row;
        context.Items.Upsert(row.CallId, row);
    }
}
```

- `Key` is how the state is stored; it must be unique in a thread. Use a prefix of your own.
- `Matches` limits which events reach `Reduce`. It defaults to every event.
- A claim can come before the call starts; it applies when the call appears. The first extension to claim a call keeps it. Claimed calls stay in the thread's projection (`ToolCall.ClaimedBy` names the extension), but the transcript and tool groups leave them out.
- Use `Disposition.IsError()` rather than the result text to decide whether a call failed.
- Writes take effect when `Reduce` returns. A `Reduce` that throws writes nothing, and the extension is reported through `AgentThread.Faulted`.

## Where a row goes

A new row goes where its event arrives. If a turn is running on that event's thread, the row is part of the turn's work, drawn among its reasoning and tool calls. Otherwise it goes on the timeline, at the point it was written. A subagent's events put rows in that subagent's projection.

In `WorkDisplay.Collapsed`, rows in a turn's work are folded away with the rest of it.

## Add the extension to the thread

```csharp
var deploy = new DeployTracking();
var thread = await AgentThread.OpenAsync(services, app.AsThreadDispatcher(), target, new AgentThreadOptions
{
    Hierarchy = AgentEventHierarchy.ThreadAndDescendants,
    Extensions = [deploy]
});

var state = thread.Projection.GetState(deploy);
```

`GetState` reads the extension's current state. Read it on the dispatcher.

## Map payloads to cells

`AgentTranscriptOptions.Item<T>` says which cell shows a payload type. The cell is a `TranscriptCell`, so this is the first place HPD-TUI types appear.

```csharp
public sealed record DeployCell(DeployRow Row) : TranscriptCell;

var options = new AgentTranscriptOptions()
    .Item<DeployRow>(row => new DeployCell(row), row => row.IsDone);

thread.MapTranscript(transcript, options);
```

- `create` runs each time the row is written. Return `null` to hide the row.
- `isFinal` says the row is done changing, so the transcript can write it to the terminal's scrollback. Without it, a row in a turn's work is done when the turn is, and a row outside a turn is done at once. A later change to a row that was already written to scrollback rewrites the terminal's history, so pass `isFinal` for rows that change while they run.
- A row is drawn by the registration for its payload's own type, else its nearest base class, else an interface it implements. A row no registration fits is not shown.

## Draw the cell

Register a renderer for the cell type on the transcript view's `TranscriptRenderers`:

```csharp
var renderers = new TranscriptRenderers()
    .AddAgentCells()
    .Add<DeployCell>(context =>
    {
        var row = context.Cell.Row;
        var style = row.Status switch
        {
            DeployStatus.Succeeded => context.Theme.Success,
            DeployStatus.Failed => context.Theme.Error,
            _ => context.Theme.Accent
        };
        return new Text($"{context.Indent}• deploy {row.Status}", style);
    });

var transcriptView = new TranscriptView(transcript, renderers);
```

A renderer returns any HPD-TUI component. `context.Indent` is the indent for the entry's depth (two spaces per subagent level). Adding a renderer for a cell type again replaces the earlier one.

## Add a page

State that is not a transcript row is a page: a component your app shows through `PageNavigation`. Read the extension's state from the projection and draw again when it changes.

```csharp
IComponent DeployPage(AgentThread thread, DeployTracking deploy)
{
    var text = new Text("");
    void Refresh() => text.SetText(string.Join('\n',
        thread.Projection.GetState(deploy).Rows.Values.Select(row => $"{row.Target}  {row.Status}")));

    thread.Changed += changes =>
    {
        if (changes.IsReset || (changes.State & ThreadStateChanges.Extensions) != 0)
            Refresh();
    };
    Refresh();
    return text;
}

commands.Register(new CommandDescriptor("deploys", _ => navigation.GoTo("acme.deploys"))
{
    Description = "Show deploys",
    Category = "Deploy"
});
```

Your layout decides what `acme.deploys` shows when it is the active page. `ThreadStateChanges.Extensions` is set whenever some extension's `Reduce` ran.

## Keep HPD-TUI out of payloads

The rule: payloads and state carry no HPD-TUI types. Only the cells, renderers, views and pages do. That keeps the state usable by any front end (a test, a web UI, another terminal app), and it keeps the reducer testable without a screen. The coding TUI enforces this with a test.

## Worked example: the coding TUI

`HPD-Agent.Harness.Coding.TUI` shows coding tool calls as rows. Each feature is one extension:

| Extension | Rows |
| --- | --- |
| `CodingExploration` | One row per assistant message that folds its ReadFile, Grep, GlobSearch and ListDirectory calls. |
| `CodingCommands` | One row per command: lifecycle, bounded output, exit state. |
| `CodingFileChanges` | One row per edit or write, with its diff and its diagnostics. |
| `CodingDebugger` | Debug calls, sessions, stops and breakpoints. |
| `CodingLanguageServers` | No rows. State for a page. |
| `CodingSubAgents` | One row per delegation. |
| `CodingHarnessTools` | One row per thread while the coding tools expand. |

Each one claims the tool calls it shows, so those calls have no default tool row, and writes its rows with `context.Items.Upsert`. Rows are plain records in `HPD.Agent.Harness.Coding.TUI.Threads`.

Putting it together:

```csharp
var exploration = new CodingExploration();
var commandsExt = new CodingCommands();
var files = new CodingFileChanges();
var debugger = new CodingDebugger();
var servers = new CodingLanguageServers();
var subAgents = new CodingSubAgents();
var harness = new CodingHarnessTools();

var thread = await AgentThread.OpenAsync(services, app.AsThreadDispatcher(), target, new AgentThreadOptions
{
    Hierarchy = AgentEventHierarchy.ThreadAndDescendants,
    Extensions = [exploration, commandsExt, files, debugger, servers, subAgents, harness]
});

var theme = CodingHarnessTuiTheme.Default;
thread.MapTranscript(transcript, new AgentTranscriptOptions().AddCodingItems());
var renderers = new TranscriptRenderers().AddAgentCells().AddCodingCells(theme);

pages.Add(new DebugStatusPage(thread.Projection, debugger, theme));
pages.Add(new LanguageServerStatusPage(thread.Projection, servers, theme));
commands.Register(DebugStatusPage.Command(navigation));
commands.Register(LanguageServerStatusPage.Command(navigation));
```

`AddCodingItems()` is a set of `Item<T>` registrations (a command row stays live while it runs, so it passes `isFinal`). `AddCodingCells(theme)` registers the renderers. The pages read extension state from the projection and are placed by your app.

Nothing is wired for you. Choose the extensions you want, and show the pages you want. See [Coding TUI](../harnesses/coding-tui.md) for the harness.

## Related

- [Terminal UI overview](./overview.md)
- [Composition](./composition.md)
- [Local runtime](./local-runtime.md)
- [Coding TUI](../harnesses/coding-tui.md)
