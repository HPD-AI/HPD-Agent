# ToolGraph runs plans of tool calls

This pre-1.0 change adds ToolGraph. One middleware hook is removed (below); there are no aliases. Nothing else changes for an agent that does not use ToolGraph.

An agent with `WithToolGraph()` gives the model one more tool, `execute_tool_graph`. The model sends a plan of tool calls, HPD checks it, and runs it without a model round trip between the steps. Every step is an ordinary call with the usual permissions, middleware and events.

```csharp
var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithToolHarness<IssueTools>()
    .WithToolGraph(g => g with { MaxSteps = 32 });
```

```json
{ "name": "assistant", "toolGraph": { "maxSteps": 32 } }
```

See [ToolGraph](../guides/tools/tool-graph.md) and the [plan reference](../reference/tool-graph-plan.md).

## Added

- `AgentConfig.ToolGraph`, `ToolGraphConfig` and `WithToolGraph(...)`
- `AgentRunConfig.ToolGraph` and `ToolGraphRunPolicy`, to override `MaxSteps`, `MaxConcurrency` and `Timeout` for one run (`ToolGraphRunPolicy` is renamed `ToolGraphConfigOverrides` in [One Definition Per Setting](one-definition-per-setting.md))
- `AgentRuntimeBuilder.WithToolGraphFunction(...)`, to add host expression functions to plans
- `BeforeFunctionContext.Group` and `AfterFunctionContext.Group` (`InvocationGroupView`), `InvocationIdentity`, and `PlanLink` on the calls a plan makes. The group kinds are `Single`, `ModelBatch`, `PlanLayer` and `EachItems`.

## Removed

- `BeforeParallelBatchAsync`, `BeforeParallelBatchContext` and `ParallelFunctionInfo`. A single call is now a group of one, and every group is admitted through `BeforeFunctionAsync`. A middleware that decided for a whole batch reads `context.Group` and decides on the first call (`Group.IsFirst`), then records the decision in its state.

## Behavior to know

- With ToolGraph on, `ToolOutputs.ShowResultShape` is on unless you set it. Setting it to `false` is an error.
- `FullSchema = true` is refused for agents on the `google-ai` provider.
- A plan the model chooses to run in the background is journaled and carries on after a restart. Foreground plans do not.
- A background plan's result reaches the model whole, as a hidden assistant call and its tool result.
