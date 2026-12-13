# Multi-Turn Sessions

A session gives the agent conversation state scoped to one workspace or conversation. It survives process restarts when you configure a durable session store. Use a session when the next turn should remember earlier turns.

Continue in the same `HpdAgentQuickstart` folder from [Hello Agent](hello-agent.md). This page adds `CreateSessionAsync(...)` and runs each turn through the thread handle it returns.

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

var chat = await runtime.CreateSessionAsync("getting-started-chat");

var first = await chat.RunAsync("My project is called Atlas. Remember that.");

Console.WriteLine(first.Text);

var second = await chat.RunAsync("What is my project called?");

Console.WriteLine(second.Text);
```

Run it:

```bash
dotnet run
```

## You Succeeded If

The second answer should identify the project name as `Atlas`.

## What Happens

`CreateSessionAsync(...)` creates the session and its first thread, and returns a `ThreadHandle` for that thread. `chat.SessionId` is the session's id; the first thread gets a generated id, `chat.ThreadId`.

The first `RunAsync(...)` writes a user turn and assistant turn into that thread.

The second `RunAsync(...)` runs on the same thread, so the model receives the previous thread history. A handle holds no state of its own: it is the thread's address and the runtime that runs it. Store `chat.SessionId` (or `chat.Key`) to come back later; [Save Sessions And State](persistence.md) shows that, and [Threads](threads.md) shows a second conversation path.

Use this shape for chat apps, command loops, hosted assistants, and any flow where the user expects context to carry forward.

## What Persists

With a durable session store, HPD persists the conversation container, not just the final assistant text.

The thread stores the projected transcript for one conversation path. That is the history the model sees on the next turn on the same thread.

The session stores metadata shared across threads, plus session-scoped middleware state such as remembered permission choices or user/session preferences.

The thread also stores thread-scoped middleware state. Use thread scope for state that should fork with the conversation path, such as plan progress or memory pointers derived from that thread. Compaction derives from current model input and canonical checkpoints rather than persistent middleware state.

The default in-memory session store keeps sessions in the current process. Add persistence before relying on session ids across restarts.

## Common Mistakes

If the agent forgets the first turn, make sure both turns run through the same handle, not `runtime.RunAsync(...)` without a session, which starts a new session each time.

## Sessions And Threads

A session is the conversation container.

A thread is one path through that conversation.

Most apps start with one session and its first thread. Threads become useful when you want alternatives, drafts, retries, subagent work, or user-visible forks.

## Next

Next: turn this into an interactive assistant in [Tiny Console Chat Loop](chat-loop.md).

Optional: fork the conversation in [Threads](threads.md).

Go deeper: see [Sessions, Threads, And Events](../concepts/sessions-threads-and-events.md).
