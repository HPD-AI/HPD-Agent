# Terminal UI

HPD Agent does not ship a terminal app framework of its own. A terminal UI for an agent is an ordinary app built from three pieces, and you own the app.

| Piece | Package | What it gives you |
| --- | --- | --- |
| HPD-TUI | `HPD-TUI` | The screen: components, layout, prompt, dialogs and flows, commands, pages, and a streaming Markdown transcript. It knows nothing about agents. |
| Agent glue | `HPD-Agent.TUI` | `AgentThread` follows one agent thread, `MapTranscript` draws it, `ShowRequestsWith` turns permission and question requests into dialogs, and `thread.Actions` writes back. |
| Sample app | `samples/HPD-Agent.TUI.Sample` | A complete chat app (header, status line, commands, session and agent browsers, model picker). Copy it and change it. Nothing in it is a framework API. |

The glue talks only to the ten `HPDAgentHostingServices` interfaces. It does not know whether the agent runs in your process or on a server.

## The shape of an app

An app creates the services, opens an `AgentThread`, connects the thread to a transcript and a dialog service, and sends prompt text through `thread.Actions`.

```csharp
var config = new AgentConfig { Name = "assistant", AllowUserQuestions = true }
    .WithInstructions("You are a helpful assistant.")
    .WithProvider("openrouter", "qwen/qwen3.7-plus");

var runtime = await new AgentRuntimeBuilder()
    .WithInMemorySessionStore()
    .WithPermissions()
    .AddAgent("assistant", config, isDefault: true)
    .BuildAsync();
await using var host = new HPDAgentHost(runtime);
var services = HPDAgentHostingServices.Create(host);

using var app = new ManagedTerminalTuiApplication(new ConsoleTerminal());
var thread = await AgentThread.OpenAsync(services, app.AsThreadDispatcher(), ThreadTarget.Draft("assistant"));

var transcript = new TranscriptModel();
var transcriptView = new TranscriptView(transcript, new TranscriptRenderers().AddAgentCells());
thread.MapTranscript(transcript);

var layout = new Stack(Orientation.Vertical);
var dialogHost = new DialogHost(layout, app.Focus);
var dialogs = new DialogService(dialogHost, new DialogServiceOptions
{
    Presentation = DialogPresentation.Inline,
    Dispatcher = app,
    RequestRender = app.RequestRender
});
thread.ShowRequestsWith(dialogs);

var prompt = new PromptModel { Prefix = "> " };
var controller = new PromptController(prompt)
{
    Submitted = text =>
    {
        var message = text.ToString().Trim();
        if (message.Length > 0)
            _ = thread.Actions.SubmitAsync(message);
    }
};
var promptView = new PromptView(prompt, controller);

layout.Add(transcriptView, fill: true)
    .Add(dialogs.InlineDialogs)
    .Add(promptView);

app.SetRoot(dialogHost);
app.SetFocus(promptView);
await app.RunAsync();
```

That is a working chat screen: streamed Markdown replies, reasoning, tool calls, and permission and question dialogs. A header, a status line, commands, a model picker and session browsing are more HPD-TUI code calling `thread.Actions`. The sample shows all of them.

The `using` lines for this and the other pages are `HPD.Agent`, `HPD.Agent.Hosting.Lifecycle`, `HPD.Agent.TUI`, `HPD.Agent.TUI.Threads`, and the `HPD.TUI.*` namespaces (`Components`, `Controllers`, `Flows`, `Layout`, `Models`, `Rendering`, `Terminal`, `Transcript`, `Views`).

## In process or remote

The only line that changes is where the services come from.

```csharp
// In the same process: a runtime you built.
var services = HPDAgentHostingServices.Create(new HPDAgentHost(runtime));

// On a server that maps the HPD Agent API (package HPD-Agent.Hosting.Remote).
var services = await HPDAgentHostingServices.ConnectAsync(new Uri("https://agents.example.com/api"));
```

Everything after that, including `AgentThread`, the transcript and the dialogs, is the same code. See [Local runtime](./local-runtime.md) and [Hosted runtime](./hosted-runtime.md).

## Where things go

| You want to | Where it lives |
| --- | --- |
| Change layout, colors, keys, commands | Your app, with HPD-TUI components. See [Composition](./composition.md). |
| Change how a thread is drawn (work grouping, reasoning, tool rows) | `AgentTranscriptOptions` on `MapTranscript` |
| Change how permissions and questions are asked | `AgentRequestOptions` and `AgentRequests.Handle` |
| Send a message, cancel, compact, fork, switch thread | `thread.Actions` |
| Pick a model | Your app, through `thread.Actions.RunConfig`. The sample has a `/model` picker. |
| Configure the agent, tools, permissions, compaction, session store | The runtime and the `AgentConfig`, not the TUI |
| Show your own rows for your own tools | A thread extension. See [Extensions](./extensions.md). |
| Coding agent views (diffs, commands, debugger) | [Coding TUI](../harnesses/coding-tui.md) |

## Run the sample

From `dotnet/HPD-Agent.Framework`:

```bash
# A scripted model: no API key, nothing stored on disk.
dotnet run --project samples/HPD-Agent.TUI.Sample -f net10.0 -- demo

# A real model through OpenRouter, in this process.
export OPENROUTER_API_KEY=...
dotnet run --project samples/HPD-Agent.TUI.Sample -f net10.0 -- direct

# The same app over HTTP.
dotnet run --project samples/HPD-Agent.TUI.Sample -f net10.0 -- serve --urls http://localhost:5100
dotnet run --project samples/HPD-Agent.TUI.Sample -f net10.0 -- connect http://localhost:5100
```

In every mode the sample builds one `HPDAgentHostingServices` and the chat app uses only that.

## Keys in the sample

| Key | Does |
| --- | --- |
| Enter | Send the message, or run the `/command`. While a turn runs, the message joins the running turn. |
| Esc | Close a dialog. On a question it puts the question aside (`/questions` brings it back). Otherwise it cancels the running turn. |
| Tab, Up, Down | Complete a command or argument |
| PageUp, PageDown | Scroll the transcript |
| Shift+Tab | Move focus between the prompt and the transcript |
| Ctrl+C | Quit |

These are the sample's choices, not framework behavior.

## Related

- [Local runtime](./local-runtime.md)
- [Hosted runtime](./hosted-runtime.md)
- [Composition](./composition.md)
- [Extensions](./extensions.md)
- [Coding TUI](../harnesses/coding-tui.md)
