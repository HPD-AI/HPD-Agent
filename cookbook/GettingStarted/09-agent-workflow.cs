#:package HPD-Agent.Framework
#:package HPD-Agent.Providers.OpenAI
#:package HPD-Agent.Workflows
#:property TargetFramework=net10.0

// This sample connects two agents into one workflow.

using HPD.Agent;
using HPD.Agent.Providers.OpenAI;
using HPD.Agent.Workflows;

// The runtime holds the agents; the workflow says in what order they run.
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

// Workflow events are optional, but useful for progress output and for UIs that show which node is running.
using var agentStarted = runtime.Subscribe<WorkflowAgentStartedEvent>(evt =>
    Console.WriteLine($"{evt.AgentId} started"));

using var edgeTraversed = runtime.Subscribe<WorkflowEdgeTraversedEvent>(evt =>
    Console.WriteLine($"{evt.FromNodeId} -> {evt.ToNodeId}"));

var result = await runtime.RunWorkflowAsync(
    "launch-note", "Explain why HPD Agent sessions and threads matter.");

if (!result.Success)
    throw new InvalidOperationException(result.Error);

Console.WriteLine(result.Output);
