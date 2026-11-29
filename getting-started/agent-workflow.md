# Build A Multi-Agent Workflow

A workflow connects multiple agents into a graph.

Use a workflow when the work is naturally split across roles, stages, or handoffs.

This page is an orchestration detour after the single-agent basics. If you are still on the first path, finish [Save Sessions And State](persistence.md) first. This workflow sample runs in the console project, separate from the ASP.NET host created on the final first-path page.

Continue in the console project used by the main getting-started path. Install the workflow package alongside the framework and provider packages:

## Add The Package

```bash
dotnet add package HPD-Agent.Framework --version 0.9.7
dotnet add package HPD-Agent.Providers.OpenAI --version 0.9.7
dotnet add package HPD-Agent.MultiAgent --version 0.9.7
```

## Add Program.cs

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;
using HPD.MultiAgent;

var workflow = await AgentWorkflow.Create()
    .WithName("launch-note")
    .AddAgent("researcher", new AgentConfig()
        .WithOpenAI(model: "gpt-5-mini")
        .WithInstructions("Find the most important points. Keep the research concise."))
    .AddAgent("writer", new AgentConfig()
        .WithOpenAI(model: "gpt-5-mini")
        .WithInstructions("Turn the research into a short, friendly launch note."))
    .From("researcher").To("writer")
    .BuildAsync();

using var started = workflow.Subscribe<WorkflowAgentStartedEvent>(evt =>
    Console.WriteLine($"{evt.AgentId} started"));

using var completed = workflow.Subscribe<WorkflowAgentCompletedEvent>(evt =>
    Console.WriteLine($"{evt.AgentId} finished"));

var result = await workflow.RunAsync("Explain why HPD Agent sessions and threads matter.");

if (!result.Success)
{
    throw new InvalidOperationException(result.Error, result.Exception);
}

Console.WriteLine(result.FinalAnswer);
```

Run it:

```bash
dotnet run
```

## What Happens

`AgentWorkflow.Create()` starts a workflow graph.

`AddAgent(...)` adds named agent nodes. Each node is an agent definition, an `AgentConfig`, like
the one in [Hello Agent](hello-agent.md). The workflow builds one `AgentRuntime` the first time it
runs and registers every node's definition under its node id, so `researcher` and `writer` are the
agent ids its events report.

`From("researcher").To("writer")` connects the researcher output to the writer input.

`RunAsync(...)` starts at the graph entry node and follows the graph until the workflow completes.

Workflow events let a UI or log show which node is running while the workflow executes.

## Workflow Or Subagent

Use a workflow when the orchestration is explicit and graph-shaped.

Use a subagent when one agent should call another specialist as a tool during its own turn.

## Next

Next: expose an agent over HTTP in [ASP.NET Hosting](aspnet-hosting.md), or return to the broader [Getting Started](index.md) path.

Go deeper: for workflow patterns, routing, handoffs, events, and configuration, see [Multi-Agent Overview](../guides/multi-agent/overview.md).
