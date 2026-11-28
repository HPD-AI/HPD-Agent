# Typed runtime errors and runtime-owned validation

This pre-1.0 change replaces errors recognised by message text with exception types and makes the runtime validate every definition it writes. It is breaking; there are no aliases.

```csharp
try { await agent.Definitions.CreateAsync("writer", config); }
catch (AgentDefinitionExistsException) { }
catch (AgentDefinitionReadOnlyException e) { /* e.Owner */ }
catch (ValidationException e) { /* e.Errors */ }
```

## Added

| API | Purpose |
| --- | --- |
| `AgentDefinitionExistsException`, `AgentDefinitionReadOnlyException` | Thrown by `agent.Definitions` for a taken id and for a code-owned id |
| `ThreadHasChildrenException`, `ThreadExecutionActiveException` | Thrown by `DeleteThreadAsync` |
| `AgentBuilder.WithDefinitionValidationLimits(limits)` | Limits for every definition the runtime builds or writes |
| `agent.Definitions.Validate(config)` | The errors in a definition under the runtime's limits |
| `IAgentStore.CreateAsync(agent)` | Atomically saves a definition only when its id is free |

## Removed and changed

| Before | After |
| --- | --- |
| `InvalidOperationException` with `definition_exists:` or `definition_id_reserved:` | `AgentDefinitionExistsException` or `AgentDefinitionReadOnlyException` |
| `InvalidOperationException` with `thread_has_children:` or `thread_execution_active:` | `ThreadHasChildrenException` or `ThreadExecutionActiveException` |
| `Definitions.CreateAsync` loaded the id, then saved, so two creates could both succeed | It uses `IAgentStore.CreateAsync`; the second create throws `AgentDefinitionExistsException` |
| `Definitions.CreateAsync` and `UpdateAsync` did not validate | They throw `ValidationException` |
| `HPDAgentHostTransportOptions.ValidationLimits` | Removed. Call `WithDefinitionValidationLimits` in the recipe |
| Hosted delete of a thread with a live execution returned `409` with no code | `409 ThreadExecutionActive` |
