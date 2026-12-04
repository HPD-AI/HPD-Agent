# The iteration limit is a hard stop

This pre-1.0 change removes continuation prompts. A turn now ends once it has made `MaxAgenticIterations` model calls (default 10). It is breaking; there are no aliases.

Before, the limit applied only when `ContinuationPermissionMiddleware` was registered, and that middleware asked the user whether to continue. Without it, a turn had no iteration limit.

After, the agent loop enforces the limit itself. A turn that reaches it finishes with the termination reason `Maximum iterations (N) reached`, reported by `MessageTurnFinishedEvent.TerminationReason`. Raise the limit for agents that need longer turns:

```csharp
var assistant = new AgentConfig().WithMaxFunctionCallTurns(40);
```

## Removed

- `ContinuationPermissionMiddleware`
- `ContinuationRequestEvent` and `ContinuationResponseEvent` (`CONTINUATION_REQUEST`, `CONTINUATION_RESPONSE`)
- `AgentConfig.ContinuationExtensionAmount` and `WithContinuationExtensionAmount`
- The Studio `agent.continuation.respond` command
