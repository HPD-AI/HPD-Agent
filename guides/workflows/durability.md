# Durable workflows

## Stored workflows

```csharp
await runtime.Workflows.CreateAsync("post", config);
await runtime.Workflows.UpdateAsync("post", changed, expectedRevision: revision);
await runtime.RunWorkflowAsync("post", "go");
```

`runtime.Workflows` lists, gets, validates, creates, updates, and deletes. Workflows registered in code are read-only.
A run keeps the revision it started with.

Definitions and run progress live in one HPD-Graph store: in memory by default, or a `JsonGraphDefinitionStore` or
the HPD Base store given to `WithWorkflowStore`.

## Resume

A run that the application stopped, or whose process died, can be carried on.

```csharp
var unfinished = await runtime.WorkflowRuns.ListUnfinishedAsync();
await runtime.WorkflowRuns.ResumeAsync(unfinished[0].RunId);
```

Completed nodes do not run again, and a pending approval is asked again. Resume is explicit.

- A map or sub-graph interrupted part way runs again from its start.
- Nodes running side by side when the run stopped run again.
- Workflows run as tools are not resumable.

Resuming needs a durable session store and workflow store.

A run keeps its run configs, so a resumed run uses them unless you pass others. Parts that exist only in code, such as
a client object, are not saved: resume such a run with its configs.

## Queue and schedule

```csharp
var ticket = await runtime.QueueWorkflowAsync("report", "Nightly summary.", new WorkflowQueueOptions
{
    DueAt = tonight,
    IdempotencyKey = "report-today",
    RunConfigs = [new WorkflowRunConfig { Clients = new AgentClientsConfigOverrides { Chat = new ChatClientConfigOverrides { Temperature = 0.2 } } }]
});

await runtime.WorkflowRuns.CancelAsync(ticket.RunId);
```

The queue is in memory unless `WithWorkflowQueue` gives another; its jobs are lost when the process stops. A durable
queue needs durable session and workflow stores. A job runs on a runtime that is running when it is due.

Read a run's state and result with `runtime.WorkflowRuns.GetAsync(sessionId, runId)`.

## HPD Base

```csharp
services.AddHPDBase(builder => builder.AddHpdWorkflowStore() /* and your store */);
services.AddHpdBaseWorkflowStore();
services.AddHpdBaseWorkflowQueue();
```
