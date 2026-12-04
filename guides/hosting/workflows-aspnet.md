# Hosting workflows

```bash
dotnet add package HPD-Agent.Workflows.AspNetCore
```

```csharp
builder.Services.AddHPDAgentRuntime(runtime => runtime
    .AddAgent("writer", writer)
    .AddWorkflow("post", AgentWorkflow.FromFile("post.yaml")));

app.MapHPDAgent();
app.MapHPDWorkflowApi();
```

| Route | Purpose |
| --- | --- |
| `GET /workflows`, `GET /workflows/{workflowId}` | Read definitions |
| `POST /workflows`, `PATCH` and `DELETE /workflows/{workflowId}` | Change stored definitions |
| `POST /workflows/{workflowId}/runs` | Start or queue a run |
| `GET /sessions/{sessionId}/workflow-runs`, `.../{runId}` | State and result |
| `POST /workflow-runs/{runId}/resume`, `.../cancel` | Resume or cancel |

A started run answers `202` with `runId`, `sessionId`, and `rootThreadId`. Send `queued`, `dueAt`, or an
`Idempotency-Key` header to queue it. `runConfigs` sets run configs for the run:

```json
{ "input": "go", "runConfigs": [ { "node": "write", "run": { "clients": { "chat": { "temperature": 0.2 } } } } ] }
```

Watch a run with `GET /sessions/{sessionId}/threads/{rootThreadId}/events?hierarchy=threadAndDescendants`, and answer
approvals with `POST /sessions/{sessionId}/threads/{rootThreadId}/responses`.

Clients: `HpdWorkflowClient` in `HPD-Agent.Client`, and `WorkflowClient` in the TypeScript package.

::: warning
The routes carry no authorization of their own. A workflow can define agents and set run configs, including security, so protect the routes that change
definitions as you protect agent definitions, or turn them off with `MapDefinitionChanges`.
:::
