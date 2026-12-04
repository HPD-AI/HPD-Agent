# Workflows as tools

A `[Workflow]` method on a tool harness lets an agent run a workflow as a tool.

```csharp
public sealed class ReportHarness
{
    [Workflow("Researches a topic and writes about it.")]
    public static GraphBuilder Report() => AgentWorkflow.Create("report")
        .AddAgent("research", "researcher")
        .AddAgent("write", "writer")
        .Start("research")
        .From("research").To("write").Done();
}
```

The method returns a `GraphBuilder`, a `GraphConfig`, or `WorkflowRef.FromId("triage")` for a registered or stored
workflow. The workflow runs on the caller's runtime and in its session, and its events and permission requests are seen
under the caller's thread. The tool returns the workflow's output.

| Property | Meaning |
| --- | --- |
| `Name`, `Description` | How the model sees the tool |
| `TimeoutSeconds` | Limit for the whole call; none by default |
| `InvocationModePolicy` | Whether the call can run in the background |

A workflow's agents borrow the caller's model when they have none. Settings for them go in
`AgentRunConfig.FeatureRunConfigs` as `WorkflowRunConfig` entries. Workflow tools nest at most four deep.
