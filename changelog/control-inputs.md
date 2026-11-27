# Control inputs

This pre-1.0 change makes answering requests and cancelling work input events run through `agent.RunAsync(...)`, like every other input. It is breaking; there are no aliases.

## Respond

`RespondInputEvent` carries an `IAgentResponseEvent` back to the request that is waiting for it:

```csharp
using var permissions = agent.Subscribe<PermissionRequestEvent>(async ValueTask (request) =>
{
    await agent.RunAsync(new RespondInputEvent
    {
        Response = new PermissionResponseEvent(request.PermissionId, request.SourceName, "allow_once")
    });
});
```

The run returns `AgentInputResult.Responded` with the `AgentRespondResult`. A late or unknown response is reported as not accepted rather than thrown. A `Response` that is not an `IAgentResponseEvent` is rejected with `ArgumentException`.

## Cancel

`CancelInputEvent` cancels exactly one target: a live thread execution (`SessionId`, `ThreadId`, `ThreadExecutionId`) or a runtime-owned operation (`OperationId`). It returns `AgentInputResult.Control` with the disposition, so a mismatched or finished execution is reported, not retried.

Both are active-control inputs: they run beside the work they target instead of queueing behind it.

## Removed and changed

| Before | After |
| --- | --- |
| `agent.AnswerRequestAsync(response)` | `agent.RunAsync(new RespondInputEvent { Response = response })` |
| `agent.TryAnswerRequestAsync(response)` returned `AgentRespondResult` | The same run returns `AgentInputResult.Responded` with `Result` |
| `agent.CancelOperationAsync(operationId)` | `agent.RunAsync(new CancelInputEvent { OperationId = operationId })` |
| Exact-execution cancellation through `IThreadExecutionController.CancelAsync(...)` | `agent.RunAsync(new CancelInputEvent { SessionId, ThreadId, ThreadExecutionId })` |

`FunctionExecutionContext.CancelOperationAsync(...)` inside tools is unchanged.
