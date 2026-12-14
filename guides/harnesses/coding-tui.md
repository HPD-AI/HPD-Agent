# Coding TUI

The coding TUI shows the coding harness in the terminal: commands with their output, file changes as diffs, exploration, the debugger, subagent delegations, and pages for language servers and background commands. It is a separate NuGet package, `HPD-Agent.Harness.Coding.TUI`. The harness package, `HPD-Agent.Harness.Coding`, carries no UI.

Each coding feature is a [thread extension](../tui/extensions.md). Add the extensions you want to a thread, map their rows into the transcript, and draw the rows with the coding cells. Nothing is wired for you.

## Install

```bash
dotnet add package HPD-Agent.Harness.Coding.TUI
```

It depends on the harness (`HPD-Agent.Harness.Coding`), on `HPD-TUI` and on the agent glue (`HPD-Agent.TUI`). Read [Terminal UI overview](../tui/overview.md) and [Composition](../tui/composition.md) first: this page adds the coding pieces to an app built the way they describe.

## What you get

The extensions are in the namespace `HPD.Agent.Harness.Coding.TUI.Threads`. Each one claims the tool calls it shows, so those calls have no default tool row. A call that an extension does not show keeps its default row.

| Extension | Claims | Shows |
| --- | --- | --- |
| `CodingExploration` | `ReadFile`, `Grep`, `GlobSearch`, `ListDirectory` | One row per assistant message that folds its reads and searches, with at most 64 operations. |
| `CodingCommands` | `ExecuteCommand` | One row per command: running, backgrounded, completed, failed or cancelled, with bounded output (400 lines, 64 KB). Background stop and output results update the command's row. |
| `CodingFileChanges` | `EditFile`, `WriteFile` calls that changed a file | One row per changed file with its diff. Language-server diagnostics attach to the latest row for their file; diagnostics for a file the thread has not changed get a row of their own. A call that changed nothing keeps its default row. |
| `CodingDebugger` | `Debug` | An activity row while a call runs, a start and a completion row per debug tree, a stopped row per stop (live until the session continues) and a breakpoints row per call and kind. State for the debug page. |
| `CodingLanguageServers` | none | No rows. The current language servers, for a page. |
| `CodingSubAgents` | `SubAgents`, `explore`, `worker`, `reviewer` | One row per delegation. What the subagent does appears in its own thread. |
| `CodingHarnessTools` | `CodingToolHarness`, or a harness that inherits it | One row per thread while the coding tools expand, however often they expand. |

How an extension reads events, claims calls and writes rows is in [Extensions](../tui/extensions.md); this page does not repeat it.

## Wire it

```csharp
using HPD.Agent.Harness.Coding.TUI;
using HPD.Agent.Harness.Coding.TUI.Threads;

var exploration = new CodingExploration();
var commandExt = new CodingCommands();
var files = new CodingFileChanges();
var debugger = new CodingDebugger();
var servers = new CodingLanguageServers();
var subAgents = new CodingSubAgents();
var harness = new CodingHarnessTools();

var thread = await AgentThread.OpenAsync(services, app.AsThreadDispatcher(), target, new AgentThreadOptions
{
    Hierarchy = AgentEventHierarchy.ThreadAndDescendants,
    Extensions = [exploration, commandExt, files, debugger, servers, subAgents, harness]
});

var theme = CodingHarnessTuiTheme.Default;

// Rows into the transcript, and cells that draw them.
thread.MapTranscript(transcript, new AgentTranscriptOptions().AddCodingItems());
var renderers = new TranscriptRenderers().AddAgentCells().AddCodingCells(theme);

// Pages, placed by your app.
pages.Add(new CodingCommandsPage(thread.Projection, commandExt, theme));
pages.Add(new CodingBackgroundCommandsPage(thread.Projection, commandExt, theme));
pages.Add(new LanguageServerStatusPage(thread.Projection, servers, theme));
pages.Add(new DebugStatusPage(thread.Projection, debugger, theme));

commands.Register(new CommandDescriptor("commands", _ => navigation.GoTo(CodingCommandsPage.PageId))
{
    Description = "Show coding commands",
    Category = "Coding"
});
commands.Register(new CommandDescriptor("background", _ => navigation.GoTo(CodingBackgroundCommandsPage.PageId))
{
    Description = "Show background commands",
    Category = "Coding"
});
commands.Register(LanguageServerStatusPage.Command(navigation));
commands.Register(DebugStatusPage.Command(navigation));
```

`AddCodingItems()` registers the mapping from each row payload to its cell. Commands, debugger activities and debugger stops stay live while they run, even after their turn; the other rows follow their turn. `AddCodingCells(theme)` registers the renderers. Pass the renderers to your `TranscriptView`, and your layout decides what each page id shows when it is the active page, as in [Composition](../tui/composition.md).

## Pages

| Page | Id | Needs | Command helper |
| --- | --- | --- | --- |
| `CodingCommandsPage` | `hpd.coding.commands` | `CodingCommands` | none: register your own command that goes to `CodingCommandsPage.PageId` |
| `CodingBackgroundCommandsPage` | `hpd.coding.background` | `CodingCommands` | none: use `CodingBackgroundCommandsPage.PageId` |
| `LanguageServerStatusPage` | `hpd.coding.language-servers` | `CodingLanguageServers` | `LanguageServerStatusPage.Command(navigation)` (command `lsp`) |
| `DebugStatusPage` | `hpd.coding.debug` | `CodingDebugger` | `DebugStatusPage.Command(navigation)` (command `debug`) |

A page reads the state of the extension you pass it from the thread's projection, so the extension must be in the thread's `Extensions`. A page for an extension that is not in the thread throws `KeyNotFoundException` when it reads its state, so add a page only with its extension.

## Choose a subset

Use only the extensions you want. `AddCodingItems()` and `AddCodingCells()` register every coding payload and cell, which is harmless for extensions that are not in the thread: they never write rows.

```csharp
var thread = await AgentThread.OpenAsync(services, app.AsThreadDispatcher(), target, new AgentThreadOptions
{
    Hierarchy = AgentEventHierarchy.ThreadAndDescendants,
    Extensions = [new CodingExploration(), new CodingCommands(), new CodingFileChanges()]
});
thread.MapTranscript(transcript, new AgentTranscriptOptions().AddCodingItems());
```

An extension you leave out leaves its tool calls with their default tool rows. Leaving out `CodingLanguageServers` also leaves out `LanguageServerStatusPage`, and leaving out `CodingDebugger` leaves out `DebugStatusPage`. `CodingFileChanges` also reads language-server diagnostics, so it works without `CodingLanguageServers`.

## Theme

`CodingHarnessTuiTheme` holds the colors for the cells and pages: label, prefix, muted and text; the command states (running, backgrounded, completed, failed, cancelled, output, error output); diff added, removed, context and gutter; diagnostics; and the debugger (running, stopped, failed, breakpoint verified, pending and rejected, current line, source gutter). `CodingHarnessTuiTheme.Default` sets all of them. A style you leave null falls back to the terminal theme.

```csharp
var theme = new CodingHarnessTuiTheme
{
    Label = new Style(new Color(255, 205, 105), Color.Default, TextAttributes.Bold),
    CommandFailed = new Style(new Color(255, 95, 110), Color.Default),
    DiffAdded = new Style(new Color(92, 200, 125), new Color(24, 62, 38))
};
var renderers = new TranscriptRenderers().AddAgentCells().AddCodingCells(theme);
```

Pass the same theme to the pages. `AddCodingCells()` without a theme uses `Default`. To draw a row your own way, register a renderer for its cell type after `AddCodingCells`; a later registration replaces the earlier one.

## Rows in other front ends

The row payloads (`CodingCommandRow`, `CodingFileChangeRow`, `CodingExplorationRow`, `CodingSubAgentRow`, the debug rows and the extensions' state) are plain records in `HPD.Agent.Harness.Coding.TUI.Threads`. They carry no HPD-TUI types, and a test enforces it. A test, a web UI or another terminal app can run the same extensions and read the state:

```csharp
var running = thread.Projection.GetState(commandExt).ActiveForeground.Count;
```

Only the cells, renderers, views, pages and theme use HPD-TUI.

## Collapsed work

`AgentTranscriptOptions.Work` decides how a turn's work is shown. In `WorkDisplay.Collapsed`, the coding rows that sit in a turn's work (exploration, commands, file changes, subagents and the rest) are folded away with it, like the turn's tool calls. Rows written outside a running turn stay on the timeline.

## Related

- [Extensions](../tui/extensions.md): how extensions, rows, claims and cells work
- [Terminal UI overview](../tui/overview.md)
- [Composition](../tui/composition.md)
