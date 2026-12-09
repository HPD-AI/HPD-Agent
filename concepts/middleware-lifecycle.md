# Middleware Lifecycle

Middleware participates in an agent run through lifecycle hooks, wrappers, state updates, and events. Use middleware when behavior must sit around the agent loop instead of inside one tool.

Common uses include permission gates, retry policy, error formatting, tool-call timeout, logging, compaction, content handling, and UI-facing request/response events.

## Pipeline Shape

Shared middleware is registered on `AgentRuntimeBuilder` and reaches every
agent the runtime runs. Use `WithMiddleware`, `ReplaceMiddleware<T>`,
`InsertMiddlewareBefore<T>`, `MoveMiddlewareToStart<T>`, and
`RemoveMiddleware<T>` to shape that shared list. A middleware that takes
settings is declared on the agent's definition with
`AgentConfig.WithMiddleware<T>(config)`; a middleware the definition declares
supersedes the shared instance of the same type for that agent.

`ReplaceMiddleware<T>` keeps the first existing position and removes duplicate
matches. `InsertMiddlewareBefore<T>` uses the first anchor and appends when the
anchor has not been registered yet. Complete all ordering operations before
`BuildAsync()`. Each agent's pipeline order is fixed when that agent is built,
the first time it runs.

## Execution Order

Hooks follow a stack-shaped model:

| Surface | Order |
| --- | --- |
| `Before*` hooks | registration order |
| `After*` hooks | reverse registration order |
| `OnErrorAsync` | reverse registration order |
| model/function wrappers | first registered is outermost |

If middleware is registered as `A`, then `B`, then `C`, wrapper execution is:

```text
A(B(C(core)))
```

This is important for error handling. A retry middleware registered before a timeout middleware wraps the timeout behavior. A formatter registered later is closer to the core operation.

## Main Hook Families

Message-turn hooks run around a user message turn. Iteration hooks run around an agent loop iteration. Function hooks run around tool/function execution. Thread hooks run around thread fork commit. Runtime hooks run around agent start/stop.

Wrapper hooks are different from `Before*` and `After*` hooks. They receive a handler and can decide whether to call it, call it more than once, transform inputs, transform outputs, or catch errors. Function wrappers always participate. Streaming model wrappers opt in by returning a non-null stream.

Runtime start/stop hooks of shared middleware run once per `AgentRuntime`: start during `BuildAsync()`, stop when the runtime is disposed. Middleware an agent's definition declares runs its start hooks when that agent is built and its stop hooks when that agent is disposed. Every `RunAsync(...)` call uses the input, message-turn, iteration, function, thread, and error hooks. See [The Runtime And Its Agents](runtime-and-agents.md) for when agents are built.

## ToolHarness Middleware

`IToolHarnessMiddleware` inherits all `IAgentMiddleware` hooks and adds hooks
for the harness-local pipeline:

| Hook | When it runs |
| --- | --- |
| `OnHarnessActivatedAsync` | After all middleware instances for the harness are constructed |
| `OnHarnessExpandedAsync` | Once after a collapsed harness visibility transition commits |
| `OnHarnessDeactivatingAsync` | Before harness middleware disposal, in reverse order |

Harness middleware has two activation policies. `Collapse.Middlewares` is
expansion-gated. `[ToolHarnessMiddleware]` is eager and activates for each
accepted input even while the harness remains collapsed. Collapsing continues
to control visibility only.

See [ToolHarness Middleware](../guides/middleware/tool-harness-middleware.md)
for declaration and lifecycle examples.

## Hook Reference

`IAgentMiddleware` has hooks at each layer of the runtime. Override only the hooks your middleware needs.

| Layer | Hook | When it runs | Common uses |
| --- | --- | --- | --- |
| Runtime | `BeforeStartAsync` | Once, during `BuildAsync()` for shared middleware or when the agent is built for definition middleware, before the input loop starts | Allocate runtime resources, validate startup, configure audio/realtime resources |
| Runtime | `AfterStartedAsync` | Once, right after `BeforeStartAsync`, after the input loop has started | Availability diagnostics, background work that depends on the running loop |
| Runtime | `BeforeStopAsync` | Once, when the runtime (for definition middleware, the agent) is disposed, before the runtime input loop stops | Graceful drain decisions, buffer flushing, shutdown diagnostics |
| Runtime | `AfterStoppedAsync` | Once, when the runtime (for definition middleware, the agent) is disposed, after the runtime input loop has stopped and registered resources were disposed | Final telemetry, cleanup confirmation |
| Channel | `OnChannelOpenedAsync` | Once per channel key, when the key is first stored, before any input; shared middleware only | Onboarding, greetings, loading what the conversation needs |
| Input | `BeforeInputAsync` | Before an accepted input event reaches its handler | Input normalization, rejection, auditing, input-level policy |
| Input | `AfterInputAsync` | After input handling completes, fails, or is cancelled | Input metrics, diagnostics, cleanup |
| Message turn | `BeforeMessageTurnAsync` | Before processing one user message turn | RAG injection, memory retrieval, context augmentation, run-config inspection |
| Message turn | `AfterMessageTurnAsync` | After a message turn completes | Memory extraction, analytics, turn-level logging |
| Iteration | `BeforeIterationAsync` | Before each model iteration | Prompt/message modification, chat option tuning, per-iteration policy |
| Model wrapper | `WrapModelTurnStreamingAsync` | Around the streaming model turn when the middleware opts in | Retry, caching, request modification, streaming transformation, progressive metrics |
| Tool iteration | `BeforeToolExecutionAsync` | After the model returns tool calls but before tools execute | Whole-iteration tool validation, permission checks, tool filtering |
| Function batch | `BeforeParallelBatchAsync` | Before a parallel batch of functions executes | Batch-level permissions, rate limiting, batch approval |
| Function | `BeforeFunctionAsync` | Before each individual function executes | Argument validation, per-function permission checks, logging, overrides |
| Function wrapper | `WrapFunctionCallAsync` | Around the actual function body | Retry, caching, timeout, result transformation |
| Function | `AfterFunctionAsync` | After a function completes or throws | Result formatting, function telemetry, exception observation |
| Iteration | `AfterIterationAsync` | After tool results are collected for an iteration | Result aggregation, error recovery, state updates |
| Thread lifecycle | `BeforeThreadForkCommitAsync` | After a target thread has been materialized for a fork, before it is persisted | Compact copied history, stamp thread metadata, rewrite thread-local middleware state |
| Error | `OnErrorAsync` | Once for each terminal non-cancellation failure | Centralized logging, metrics, policy, graceful termination |

`HPD-Agent.Voice` adds a call level: `IVoiceCallMiddleware.OnCallStartedAsync` and `OnCallEndedAsync`, once per call. [Hook Levels](../guides/middleware/hook-levels.md) shows where every hook fires.

For the exact properties and mutable control fields on every hook context, see
[Middleware Hook Fields](../guides/middleware/hook-fields.md).

`BeforeThreadForkCommitAsync` is the fork hook. It sees both the source thread and the not-yet-persisted target thread, plus the fork point and `ThreadForkOptions`. Use it when the target thread should start differently from a raw copy, such as compacting copied history, adding thread-local metadata, or adjusting copied middleware state before the new thread becomes durable.

Fork events are a different surface. After a fork is committed, thread event projection records the committed state with durable events such as `THREAD_CREATED` with fork metadata, later `THREAD_UPDATED` header/tree changes, and `THREAD_MIDDLEWARE_STATE_COMMITTED`. Those events describe what was committed; they are not pre-commit mutation hooks.

## Streaming Wrapper Probe

`WrapModelTurnStreamingAsync(...)` uses nullable return semantics. Returning `null` means the middleware does not intercept the streaming model turn.

During pipeline construction, the framework probes each middleware once to see whether it returns a stream. If it opts in, the middleware is called again when the stream actually executes. Avoid side effects before returning the `IAsyncEnumerable`.

Prefer this shape:

```csharp
public IAsyncEnumerable<AgentModelUpdate>? WrapModelTurnStreamingAsync(
    AgentModelTurnRequest request,
    Func<AgentModelTurnRequest, IAsyncEnumerable<AgentModelUpdate>> next,
    CancellationToken cancellationToken)
{
    return RunAsync(request, next, cancellationToken);
}

private async IAsyncEnumerable<AgentModelUpdate> RunAsync(
    AgentModelTurnRequest request,
    Func<AgentModelTurnRequest, IAsyncEnumerable<AgentModelUpdate>> next,
    [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
{
    // Side effects here run during enumeration, not during the probe.
    Console.WriteLine("Model stream started.");

    await foreach (var update in next(request).WithCancellation(cancellationToken))
    {
        yield return update;
    }
}
```

Do not increment counters, emit events, mutate request-related state, or start background work before returning the stream. That work can happen during the probe even if no tokens have been enumerated yet.

## State Updates

Middleware state is immutable. Use `UpdateState(...)` for core state or multi-state atomic updates. Use `UpdateMiddlewareState<TState>(...)` for simple updates to one middleware state record.

```csharp
namespace GettingStarted;

public sealed class TurnCountingMiddleware : IAgentMiddleware
{
    public Task BeforeIterationAsync(
        BeforeIterationContext context,
        CancellationToken cancellationToken)
    {
        context.UpdateMiddlewareState<TurnCounterState>(state => state with
        {
            Count = state.Count + 1
        });

        return Task.CompletedTask;
    }
}

[MiddlewareState(Persistent = true, Scope = StateScope.Thread)]
public sealed record TurnCounterState
{
    public int Count { get; init; }
}
```

Do not read state, await unrelated work, and then write a derived value. Put the read inside the update lambda so the update is based on the current state at the time of mutation.

Use `UpdateState(...)` when you need to update loop state directly:

```csharp
context.UpdateState(state => state with
{
    IsTerminated = true,
    TerminationReason = "Stopped by middleware policy"
});
```

## Scoped Middleware

Function-level middleware can be scoped with `AsGlobal`, `ForToolHarness`,
`ForSkill`, or `ForFunction`. Scope filtering applies to all three function
surfaces:

- `BeforeFunctionAsync`
- `WrapFunctionCallAsync`
- `AfterFunctionAsync`

Model and turn hooks remain global because they do not target one function call.
Function scopes are evaluated against the current request, including any function
substitution performed by an outer wrapper.

Skill scopes use the active typed capability relationship between the skill
activation and its revealed functions. They do not depend on legacy
`IsSkillContainer` metadata.

## Error Scope

`OnErrorAsync` is the terminal failure observer for the middleware runtime. It
runs exactly once for model, function, iteration, message-turn, input, runtime,
and thread-fork failures.

Caller cancellation remains on the cancellation lifecycle and does not invoke
`OnErrorAsync`. An exception may cross several framework boundaries, but the
router marks it after the first observation so handlers do not run twice.

## Built-In Middleware Order

When the runtime builds an agent, it adds the built-in middleware its definition implies or the runtime's features need. Source-checked built-ins include content upload/reference/image middleware, retry, function timeout, error formatting, container/collapsing, client tools, and logging.

Because wrappers are first-registered-is-outermost, the recommended error-handling stack is:

```text
RetryMiddleware(FunctionTimeoutMiddleware(ErrorFormattingMiddleware(core)))
```

See [Error Handling](../guides/middleware/error-handling.md) for details.
