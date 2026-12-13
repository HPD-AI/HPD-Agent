# Build a workflow

```csharp
using HPD.Agent;
using HPD.Agent.Workflows;

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("researcher", researcher, isDefault: true)
    .AddAgent("writer", writer)
    .AddWorkflow("post", AgentWorkflow.Create("post")
        .AddAgent("research", "researcher")
        .AddAgent("write", "writer")
        .Start("research")
        .From("research").To("write").Done())
    .BuildAsync();

var result = await runtime.RunWorkflowAsync("post", "Explain the outage.");
Console.WriteLine(result.Success ? result.Output : result.Error);
```

`AgentWorkflow.Create` returns an HPD-Graph `GraphBuilder`. A workflow says where it starts, and edges say what
follows what. `AddWorkflow` checks it when the runtime is built.

## Agent nodes

`AddAgent(nodeId, agentId)` runs an agent the runtime has. `AddAgent(nodeId, agentConfig)` gives the node an agent of
its own, which does not appear in `runtime.Agents`.

A node receives the workflow's input, followed by the answer of each node with an edge into it. To say exactly what it
receives, give it a template:

```csharp
.AddAgent("review", "reviewer", node => node.WithInput(
    "Check this:\n{{write}}\nagainst:\n{{research}}\nfor: {{$input.request}}"))
```

::: v-pre
`{{node}}` is a node's answer, `{{node.field}}` one of its outputs, and `{{$input.name}}` an input of the run.
:::

`WithoutRequest()` leaves the workflow's input out of the default message.

The workflow's output is the answer of the output node. A workflow with one final node needs no declaration; otherwise
name it with `.Output("node")`.

## Threads

By default each node uses a new thread in each run.

| Setting | Effect |
| --- | --- |
| `UseOwnThread(ThreadRetention.Reuse)` | The node remembers earlier runs in the same session |
| `UseOwnThread(ThreadRetention.DeleteAfterRun)` | The thread is removed when the run ends |
| `AddThread("floor")` with `UseThread("floor")` | Nodes share one conversation |

## Code steps

A code step implements HPD-Graph's `IGraphNodeHandler<GraphContext>`. Register it with `AddWorkflowHandler`, and name
it in the graph with `AddHandlerNode`. Conditions are HPD-Graph expressions; logic that needs code is an `IGraphFunction`, registered with `AddWorkflowFunction` and called by name in an expression.
