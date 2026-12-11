# Threading

Threads let one session split into alternate conversation paths.

Use a thread when you want to explore a different answer, draft, tool path, or subagent task without overwriting the original conversation.

## Add Program.cs

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;

var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithInstructions("You are a concise product writing assistant.");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var chat = await runtime.CreateSessionAsync("getting-started-threads");

await chat.RunAsync("We are launching a developer SDK for agent apps.");

var draft = await chat.ForkAsync("playful-draft");

var direct = await chat.RunAsync("Write the launch note in a direct professional tone.");

var playful = await draft.RunAsync("Write the launch note in a warmer, more playful tone.");

Console.WriteLine("First thread:");
Console.WriteLine(direct.Text);

Console.WriteLine();
Console.WriteLine("Forked thread:");
Console.WriteLine(playful.Text);
```

Run it:

```bash
dotnet run
```

## What Happens

Both threads start from the same earlier session history.

The first thread receives the direct professional request.

The fork receives the warmer draft request.

Each thread can continue independently after the fork.

`CreateSessionAsync(...)` creates the session and its first thread and returns a handle on that thread. `chat.ForkAsync("playful-draft")` copies the thread's history into a new thread with that id and returns a handle on the fork; omit the id to have one generated. To read the fork's status or boundary, call `runtime.ForkThreadAsync(...)`, which returns a `ThreadForkResult`.

## When Threads Help

Use threads for:

- comparing alternate answers
- retrying with different instructions
- letting subagents work in isolated context
- preserving user-visible history while exploring a private path
- compacting or trimming a fork before a specialized run

## Next

Next: return to the primary path with [Save Sessions And State](persistence.md).

Go deeper: for fork options, history projection, and thread compaction, see [Thread History And Forking](../guides/sessions-and-streaming/thread-history-and-forking.md).
