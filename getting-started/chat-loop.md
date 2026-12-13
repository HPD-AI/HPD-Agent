# Tiny Console Chat Loop

This page turns the earlier pieces into a small interactive assistant. It uses one agent, one session, one thread, and a loop that keeps reading console input until you press Enter on an empty line.

Continue in the same `HpdAgentQuickstart` folder from [Hello Agent](hello-agent.md), or create a fresh console app with the same packages.

## Add Program.cs

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;

var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithInstructions("You are a concise helpful assistant.");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var chat = await runtime.CreateSessionAsync("getting-started-chat-loop");

using var output = chat.Subscribe<TextDeltaEvent>(evt => Console.Write(evt.Text));
using var finished = chat.Subscribe<MessageTurnFinishedEvent>(_ => Console.WriteLine());

while (true)
{
    Console.Write("\nYou: ");
    var input = Console.ReadLine();

    if (string.IsNullOrWhiteSpace(input))
        break;

    Console.Write("Agent: ");
    _ = await chat.RunAsync(input);
}
```

Run it:

```bash
dotnet run
```

Try:

```text
You: My project is called Atlas. Remember that.
You: What is my project called?
```

## You Succeeded If

The second answer should refer to `Atlas`. That means the loop is reusing the same session and thread, so the agent receives prior conversation history.

## What Happens

`CreateSessionAsync(...)` creates the conversation container and its first thread, and returns a `ThreadHandle` for that thread.

`chat.Subscribe<TextDeltaEvent>(...)` prints the thread's text as it arrives. A handle's subscriptions see only that thread's events; `runtime.Subscribe(...)` sees every run of the runtime.

The `while` loop reads user input and calls `chat.RunAsync(...)` for each turn. Every turn runs on the same thread, which keeps the conversation coherent.

The subscriptions observe the run. They do not start the run by themselves; `RunAsync(...)` still performs each turn.

## Common Mistakes

If the agent forgets earlier messages, make sure every turn runs through the same handle.

If nothing prints, make sure the text subscription is registered before the loop calls `RunAsync(...)`.

If the process restart loses history, add [Save Sessions And State](persistence.md).

## Next

Next: save conversations in [Save Sessions And State](persistence.md).

Optional: add behavior around turns in [Middleware](middleware.md).

