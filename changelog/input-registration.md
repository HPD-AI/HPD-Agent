# Input registration

This pre-1.0 change makes the inputs a runtime runs a property of that runtime instead of a fixed table in the framework. Packages add input types through their runtime feature. It is breaking; there are no aliases.

```csharp
public ValueTask OnBuildingAsync(AgentRuntimeFeatureContext context, CancellationToken cancellationToken)
{
    context.AddInput(AgentInputRoutingClass.Work, new SummarizeHandler());
    return ValueTask.CompletedTask;
}
```

A handler implements `IAgentInputHandler<TInput>`. Its `AgentInputContext` gives the agent's id and name, the runtime's services, the run configuration, and `RunMessagesAsync`, which runs a turn of the input's execution. Inputs a feature adds reach agents the runtime already built.

## Removed and changed

| Before | After |
| --- | --- |
| `AgentInputEvent.GetRoutingClass(type)`, static, over the framework's fixed inputs | `runtime.GetInputRoutingClass(type)`: this runtime's routing for the type, or null when it does not run it |
| No package could add an input type | `AgentRuntimeFeatureContext.AddInput<TInput>(routingClass, handler)`, for `Work` or `ActiveControl` |
| — | `IAgentInputHandler<TInput>`, `AgentInputContext` |
| Hosted `/inputs` accepted any public composed input, then failed to run one no handler took | `400 UnsupportedInput` |
