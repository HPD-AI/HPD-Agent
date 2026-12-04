# Workflows

This pre-1.0 change replaces multi-agent orchestration with workflows that run on the agent runtime. It is breaking;
there are no aliases or migration.

| Before | After |
| --- | --- |
| `HPD-MultiAgent`, `HPD.MultiAgent` | `HPD-Agent.Workflows`, `HPD.Agent.Workflows` |
| `AgentWorkflow.Create()` ... `BuildAsync()`, `workflow.RunAsync(input)` | `AgentWorkflow.Create(name)`, `AddWorkflow`, `runtime.RunWorkflowAsync(name, input)` |
| `AgentWorkflow.FromFile(path)` returning a builder | `AgentWorkflow.FromFile(path)` returning a graph for `AddWorkflow` or `runtime.Workflows` |
| `[MultiAgent]` returning `AgentWorkflowInstance` | `[Workflow]` returning `GraphBuilder`, `GraphConfig`, or `WorkflowRef` |
| `WorkflowHostBinding` | The runtime builder |
| `MapHPDMultiAgentApi` | `MapHPDWorkflowApi` |
| `WorkflowTracingObserver` | `WorkflowTracing` |
| `MetricsObserver`, `WorkflowMetrics` | Removed |
| Conversation policies, router agents, and per-layer streaming | Removed. Share a thread, use handoffs, and subscribe to events |

A thread in which an agent called a `[MultiAgent]` tool no longer loads. Workflow files use the HPD-Graph format.

Workflows can be stored, resumed, queued, scheduled, and served over HTTP. See the
[workflow guides](../guides/workflows/overview.md).
