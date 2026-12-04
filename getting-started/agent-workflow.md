# Build a workflow

A workflow runs several agents in an order you decide.

This page follows the single-agent basics. If you are still on the first path, finish
[Save Sessions And State](persistence.md) first.

## Add the package

```bash
dotnet add package HPD-Agent.Workflows
```

## Add Program.cs

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;
using HPD.Agent.Workflows;

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("researcher", new AgentConfig()
        .WithOpenAI(model: "gpt-5-mini")
        .WithInstructions("Find the most important points. Keep the research concise."), isDefault: true)
    .AddAgent("writer", new AgentConfig()
        .WithOpenAI(model: "gpt-5-mini")
        .WithInstructions("Turn the research into a short, friendly launch note."))
    .AddWorkflow("launch-note", AgentWorkflow.Create("launch-note")
        .AddAgent("research", "researcher")
        .AddAgent("write", "writer")
        .Start("research")
        .From("research").To("write").Done())
    .BuildAsync();

using var started = runtime.Subscribe<WorkflowAgentStartedEvent>(evt => Console.WriteLine($"{evt.AgentId} started"));

var result = await runtime.RunWorkflowAsync(
    "launch-note", "Explain why HPD Agent sessions and threads matter.");

Console.WriteLine(result.Success ? result.Output : result.Error);
```

```bash
dotnet run
```

## What happens

`AddAgent` on the runtime registers the agents. `AddAgent` on the workflow adds a node that runs one of them.
`From("research").To("write")` passes the research to the writer.

## Next

Expose an agent over HTTP in [ASP.NET Hosting](aspnet-hosting.md), or read the
[workflow guides](../guides/workflows/overview.md).
