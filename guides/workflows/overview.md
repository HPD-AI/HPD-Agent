# Workflows

A workflow is a graph of agents and code steps that runs on an `AgentRuntime`. Each agent node is one run of an agent,
in a session and thread of that runtime, so a workflow shares the runtime's stores, secrets, permissions, middleware,
and events.

Workflows are HPD-Graph graphs. Conditions, loops, maps, sub-graphs, approvals, and
the file format are the graph's; the `HPD-Agent.Workflows` package adds agent nodes and the runtime around them.

```bash
dotnet add package HPD-Agent.Workflows
```

| To | Read |
| --- | --- |
| Build a workflow in code | [Build a workflow](build-a-workflow.md) |
| Write one in YAML or JSON | [Workflow files](files.md) |
| Shape answers, branch, repeat, and ask a person | [Routing and answers](routing-and-answers.md) |
| Run one, watch it, and change its settings | [Run a workflow](running.md) |
| Save, resume, queue, and schedule | [Durable workflows](durability.md) |
| Let an agent call a workflow | [Workflows as tools](../tools/workflow-tools.md) |
| Serve workflows over HTTP | [Hosting workflows](../hosting/workflows-aspnet.md) |

## Workflow or subagent

Use a workflow when the order of work is explicit and graph-shaped. Use a subagent when one agent should decide, during
its own turn, whether to call a specialist.
