# Run a workflow

```csharp
var run = runtime.RunWorkflowAsync("post", "Explain the outage.", sessionId);
var started = await run.Started;      // run id, session id, root thread id
var result = await run;               // outcome, output, error, node outputs, threads
```

Without a session id a session is created.

## Watch it

Workflow events, and the agent events of its nodes, arrive through the runtime.

```csharp
using var subscription = runtime.Subscribe<AgentEvent>(evt =>
{
    if (evt.SessionId == sessionId)
        Render(evt);
});
```

Each event is labelled with `workflow.id`, `workflow.run`, and `workflow.node`. Every run ends with one
`WorkflowCompletedEvent`.

A handler subscription drops its oldest events when more than 1,024 are waiting. Read an inbox subscription when none
may be lost.

## Run settings

```csharp
await runtime.RunWorkflowAsync("post", input, runConfigs:
[
    new WorkflowRunConfig
    {
        Target = WorkflowTarget.Node("write"),
        Clients = { Chat = new ChatClientConfig { Temperature = 0.2 } }
    }
]);
```

Later settings win: the agent, the workflow's run config, the node's run config, then run entries for all nodes, then
for the node.

## Tracing

```csharp
using var tracing = new WorkflowTracing();
using var subscription = runtime.Subscribe<AgentEvent>(tracing.Observe);
```

Listen to the activity source `WorkflowTracing.SourceName`: a span for each run, with one for each node beneath it.

## Answer a channel

A workflow can answer a platform conversation's messages: see [Answer With A Workflow](../channels/overview.md#answer-with-a-workflow).
