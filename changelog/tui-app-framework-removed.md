# The TUI app framework is removed; apps are built on HPD-TUI and AgentThread

This pre-1.0 change removes the terminal app framework that `HPD-Agent.TUI` shipped. The screen comes from `HPD-TUI`,
which knows nothing about agents. `HPD-Agent.TUI` keeps only the glue: `AgentThread` follows one thread, maps it into a
transcript, shows requests as dialogs and writes back. The header, status line, commands and browsers are your app's,
and the sample app has one of each to copy. It is breaking; there are no aliases.

See [Terminal UI](../guides/tui/overview.md).

## What is gone

| Removed | Use instead |
| --- | --- |
| `HpdAgentTuiApp`, `HpdAgentTuiBuilder`, `AddAgentTuiDefaults()` | An HPD-TUI app (`ManagedTerminalTuiApplication`) with the layout, prompt and commands you choose. See [Composition](../guides/tui/composition.md). |
| `IHpdAgentTuiRuntime`, `InMemoryAgentTuiRuntime`, `AgentTuiRuntimeScope`, `DirectAgentTuiExecutionTarget`, `AgentTuiBatch` | `AgentThread.OpenAsync(services, dispatcher, ThreadTarget)` over `HPDAgentHostingServices.Create(host)`. See [Local runtime](../guides/tui/local-runtime.md). |
| `HostedAgentTuiRuntime`, `HostedAgentTuiRuntimeOptions` | The same `AgentThread` over `HPDAgentHostingServices.ConnectAsync(...)`. See [Hosted runtime](../guides/tui/hosted-runtime.md). |
| Event handlers such as `TextMessageStreamHandler` | `thread.MapTranscript(transcript)` and transcript cells (`AddAgentCells()`). Custom rows come from a [thread extension](../guides/tui/extensions.md). |
| Interaction handlers such as `PermissionRequestInteractionHandler` | `thread.ShowRequestsWith(dialogs)`, or the answer calls on `thread.Actions`. |
| Footer items (`IAgentTuiFooterItem`, `ModelStatusItem`, `AddFooterItem`, `ReplaceFooterItem`), `AgentTuiInputRunConfig` | Your own status line; `thread.Actions.RunConfig` for the run configuration. |
| `AddCodingCommandTui()`, `AddCodingExplorationTui()`, `AddCodingFileMutationTui()`, `AddCodingHarnessTui()`, `AddSubAgentTui()` | The coding thread extensions (`CodingCommands`, `CodingExploration`, `CodingFileChanges`, `CodingHarnessTools`, `CodingSubAgents`, and the new `CodingDebugger` and `CodingLanguageServers`) and the coding cells. See [Coding TUI](../guides/harnesses/coding-tui.md). |

## The same app, local or hosted

The glue talks only to the ten `HPDAgentHostingServices` interfaces, so the app code is the same whether the agent runs
in-process or on a server. Only the line that creates the services differs.

```csharp
var services = HPDAgentHostingServices.Create(host);                    // in-process
var services = await HPDAgentHostingServices.ConnectAsync(/* ... */);  // hosted
var thread = await AgentThread.OpenAsync(services, app.AsThreadDispatcher(), ThreadTarget.Draft("assistant"));
```

A hosted connection fails at connect time when the server's event or input composition differs from the client's
(`RemoteCompositionMismatchException`).
