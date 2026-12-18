# Custom Middleware

Middleware is for cross-cutting behavior that belongs inside the agent loop: logging, timing, permission checks, rate limits, request shaping, retry wrappers, result formatting, and thread/session state updates. Start with `IAgentMiddleware`, override only the hook you need, and register the instance before `BuildAsync()`.

Use the core framework package and middleware namespace:

```bash
dotnet add package HPD-Agent.Framework --version 0.9.7
```

```csharp
using HPD.Agent;
using HPD.Agent.Middleware;
```

If your sample builds an agent with OpenAI, also reference the provider package and namespace:

```bash
dotnet add package HPD-Agent.Providers.OpenAI --version 0.9.7
```

```csharp
using HPD.Agent.Providers.OpenAI;
```

## Small Timing Middleware

This middleware times each tool/function call. It uses `WrapFunctionCallAsync` because timing should surround the actual function body, including exceptions.

```csharp
using System.Diagnostics;
using HPD.Agent.Middleware;

public sealed class ToolTimingMiddleware : IAgentMiddleware
{
    public async Task<object?> WrapFunctionCallAsync(
        FunctionRequest request,
        Func<FunctionRequest, Task<object?>> handler,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            return await handler(request).ConfigureAwait(false);
        }
        finally
        {
            stopwatch.Stop();
            Console.WriteLine(
                $"{request.FunctionName} took {stopwatch.ElapsedMilliseconds} ms");
        }
    }
}
```

Register it on the runtime builder, which shares it with every agent the runtime runs:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;

var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithInstructions("You are concise.");

await using var runtime = await new AgentRuntimeBuilder()
    .WithMiddleware(new ToolTimingMiddleware())
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Say hello.");
Console.WriteLine(result.Text);
```

To give one agent its own instance instead, declare the middleware on that agent's definition: add its identity to `AgentConfig.Middlewares`, or call `AgentConfig.WithMiddleware<T>(config)` for a middleware that takes `IConfig<T>` (see [Agent Config](overview.md#agent-config)). A middleware the definition declares supersedes the shared instance of the same type for that agent.

## Hook Picker

| Need | Hook |
| --- | --- |
| Allocate or validate resources before a long-running runtime input loop starts | `BeforeStartAsync` |
| Run diagnostics or background work after the runtime input loop has started | `AfterStartedAsync` |
| Flush buffers or make graceful drain decisions before the runtime stops | `BeforeStopAsync` |
| Emit final telemetry after the runtime has stopped and resources were disposed | `AfterStoppedAsync` |
| Normalize or reject an accepted input before its handler runs | `BeforeInputAsync` |
| Record input completion, failure, cancellation, or duration | `AfterInputAsync` |
| Add context, rewrite the current user message, or inspect run config once per user turn | `BeforeMessageTurnAsync` |
| Inspect final response, persisted turn history, or total usage for a turn | `AfterMessageTurnAsync` |
| Add model context, tune chat options, skip a model call, or enforce per-iteration policies | `BeforeIterationAsync` |
| Wrap streaming model output for retries, sanitization, token accounting, or stream transforms | `WrapModelTurnStreamingAsync` |
| Inspect all tool calls the model requested before any tool runs | `BeforeToolExecutionAsync` |
| Skip all pending tools for an iteration | `BeforeToolExecutionAsync` with `SkipToolExecution = true` |
| Decide once for all calls released together, such as one approval or a quota | `BeforeFunctionAsync`, reading `context.Group` and acting when `Group.IsFirst` |
| Block or override one function call | `BeforeFunctionAsync` with `BlockExecution = true` and `OverrideResult` |
| Time, retry, time out, or transform actual function execution | `WrapFunctionCallAsync` |
| Format a function result or observe a function exception after execution | `AfterFunctionAsync` |
| Inspect tool results after an iteration | `AfterIterationAsync` |
| Adjust middleware state before a thread fork is committed | `BeforeThreadForkCommitAsync` |
| Observe each terminal non-cancellation failure | `OnErrorAsync` |

Use `BeforeToolExecutionAsync` when the model response has been parsed and you want a whole-iteration decision across all pending tool calls. Use `BeforeFunctionAsync` for decisions about one call, and read `context.Group` when the policy depends on the calls released with it, such as the group's size, kind or model order.

See [Middleware Hook Fields](hook-fields.md) for every context property,
control field, and writable result on each hook.

## Ordering

`Before*` hooks run in registration order:

```text
First.BeforeIteration()
Second.BeforeIteration()
```

`After*` hooks and `OnErrorAsync` run in reverse registration order:

```text
Second.AfterIteration()
First.AfterIteration()
```

Wrapper hooks are nested with the first registered middleware outermost:

```csharp
await using var runtime = await new AgentRuntimeBuilder()
    .WithMiddleware(new OuterMiddleware())
    .WithMiddleware(new InnerMiddleware())
    .AddAgent("assistant", assistant)
    .BuildAsync();
```

The wrapper call shape is:

```text
OuterMiddleware(InnerMiddleware(core))
```

This matters for wrappers such as retry, timeout, and formatting. If retry is registered before timeout, retry sees timeout failures from the inner wrapper and can decide whether to run the function again.

## Scoped Middleware

Function middleware can be filtered by function, ToolHarness, or active skill:

```csharp
await using var runtime = await new AgentRuntimeBuilder()
    .WithMiddleware(new ReadAuditMiddleware().ForFunction("ReadFile"))
    .WithMiddleware(new FileHarnessPolicyMiddleware().ForToolHarness("FileSystemTools"))
    .WithMiddleware(new AnalysisPolicyMiddleware().ForSkill("analyze_codebase"))
    .AddAgent("assistant", assistant)
    .BuildAsync();
```

Scope filtering applies to `BeforeFunctionAsync`, `WrapFunctionCallAsync`, and
`AfterFunctionAsync`. This means a scoped retry, timeout, or result transform
cannot leak to another function through the wrapper path.

Model and turn hooks remain global because they do not target one function call.
Function scope is evaluated against the current request, including function
substitution by another wrapper. Skill scope follows the typed active capability
relationship to functions revealed by that skill.

## Change Registration And Order

Use the runtime builder's ordering operations when a feature helper must
replace or position shared middleware:

```csharp
runtimeBuilder
    .ReplaceMiddleware<ToolTimingMiddleware>(
        new ToolTimingMiddleware())
    .InsertMiddlewareBefore<ContentLifecycleMiddleware>(
        new FunctionAuditMiddleware())
    .MoveMiddlewareToStart<RequestLoggingMiddleware>()
    .RemoveMiddleware<LegacyTelemetryMiddleware>();
```

`ReplaceMiddleware<T>` preserves the first matching position and removes
additional matches. If none exists, it appends the replacement.
`InsertMiddlewareBefore<TAnchor>` appends when the anchor is not present, which
allows the operation to run before automatic middleware composition.

Registration and ordering are construction-time operations. Finish them before
`BuildAsync()`. Each agent's pipeline is fixed when the runtime builds that agent, the first
time it runs.

## Tool And Function Decisions

To skip every tool call requested in the current model response, set the control fields on `BeforeToolExecutionContext`:

```csharp
public Task BeforeToolExecutionAsync(
    BeforeToolExecutionContext context,
    CancellationToken cancellationToken)
{
    if (context.ToolCalls.Any(call => call.Name == "delete_project"))
    {
        context.SkipToolExecution = true;
        context.OverrideResponse = new Microsoft.Extensions.AI.ChatMessage(
            Microsoft.Extensions.AI.ChatRole.Assistant,
            "I cannot run destructive tools in this mode.");
    }

    return Task.CompletedTask;
}
```

To block one function call and let the rest of the iteration continue, use `BeforeFunctionAsync`:

```csharp
public Task BeforeFunctionAsync(
    BeforeFunctionContext context,
    CancellationToken cancellationToken)
{
    if (context.Function?.Name == "delete_project")
    {
        context.BlockExecution = true;
        context.OverrideResult = "Blocked by middleware policy.";
    }

    return Task.CompletedTask;
}
```

When the policy is about the whole group, such as "ask once for approval before these calls run," read `context.Group`. Decide on the first call (`Group.IsFirst`), record the decision in middleware state, and let later calls of the group read it. The built-in permission flow authorizes each call in `BeforeFunctionAsync`.

## Read Caller-Supplied Run Context

Callers can pass application data with `AgentRunConfig.Context.Properties`.
In hooks that expose `RunConfig`, such as `BeforeFunctionAsync`, read the
entry from `context.RunConfig.Context?.Properties` and check its type before
using it. Runtime lifecycle hooks can have a null `RunConfig`, so use
`context.RunConfig?.Context?.Properties` there.

See [Pass Application Data For One Run](../tools/author-a-tool-harness.md#pass-application-data-for-one-run)
for an example of setting and reading a context value and the rules for
passing custom objects.

## Memory And Context Pattern

Middleware is the right place for app-owned memory and retrieval. The usual shape is:

1. Use `BeforeMessageTurnAsync` to inspect the user message, session id, thread id, tenant, or run config.
2. Retrieve relevant context from your application store, vector index, content store, cache, or service.
3. Add a small system message to the turn's thread history.
4. Use `AfterMessageTurnAsync` to extract useful memory signals from the final result.
5. Store durable memory bodies in your application storage, and store only small ids or cursors in `[MiddlewareState]`.

```csharp
using HPD.Agent;
using HPD.Agent.Middleware;
using Microsoft.Extensions.AI;

namespace GettingStarted;

[MiddlewareState(Persistent = true, Scope = StateScope.Thread)]
public sealed record MemoryPointerState
{
    public string? MemoryScopeId { get; init; }
}

// IMemoryStore is your app-owned abstraction over a database, vector store, or service.
public sealed class MemoryContextMiddleware(IMemoryStore memoryStore) : IAgentMiddleware
{
    public async Task BeforeMessageTurnAsync(
        BeforeMessageTurnContext context,
        CancellationToken cancellationToken)
    {
        var scopeId = context.GetMiddlewareState<MemoryPointerState>()?.MemoryScopeId
            ?? context.ThreadId
            ?? context.SessionId
            ?? "default";

        var snippets = await memoryStore.SearchAsync(
            scopeId,
            context.UserInputMessages.LastOrDefault()?.Text ?? string.Empty,
            cancellationToken);

        if (snippets.Count > 0)
        {
            context.ThreadHistory.Add(new ChatMessage(
                ChatRole.System,
                "Relevant memory:\n" + string.Join("\n", snippets)));
        }
    }
}
```

Keep this middleware boring. It should choose and inject context; the model should still decide what to do with that context. If the agent needs to intentionally save, delete, or edit memory as an action, expose that as a tool.

## Model Streaming Wrappers

`WrapModelTurnStreamingAsync` is opt-in. Return `null` when the middleware does not need streaming access. If you return an `IAsyncEnumerable<AgentModelUpdate>`, keep side effects inside the async iterator body.

The pipeline probes the wrapper during chain construction to see whether it returns `null`, then calls it again when the stream is actually enumerated. Counters, logs, event emits, and request mutations placed before returning the stream can run during the probe instead of real execution.

```csharp
using System.Runtime.CompilerServices;
using HPD.Agent.Middleware;

public sealed class ModelUpdateCountingMiddleware : IAgentMiddleware
{
    public IAsyncEnumerable<AgentModelUpdate>? WrapModelTurnStreamingAsync(
        AgentModelTurnRequest request,
        Func<AgentModelTurnRequest, IAsyncEnumerable<AgentModelUpdate>> handler,
        CancellationToken cancellationToken)
    {
        return CountUpdatesAsync(request, handler, cancellationToken);
    }

    private static async IAsyncEnumerable<AgentModelUpdate> CountUpdatesAsync(
        AgentModelTurnRequest request,
        Func<AgentModelTurnRequest, IAsyncEnumerable<AgentModelUpdate>> handler,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var count = 0;

        await foreach (var update in handler(request).WithCancellation(cancellationToken))
        {
            count++;
            yield return update;
        }

        Console.WriteLine($"Model stream produced {count} updates.");
    }
}
```

## State Updates

For middleware-local state, define a record with `[MiddlewareState]` and update it through `UpdateMiddlewareState<TState>(...)`.

```csharp
using HPD.Agent;
using HPD.Agent.Middleware;

namespace GettingStarted;

[MiddlewareState(Persistent = false)]
public sealed record TimingState
{
    public int FunctionsSeen { get; init; }
}

public sealed class FunctionCountingMiddleware : IAgentMiddleware
{
    public Task BeforeFunctionAsync(
        BeforeFunctionContext context,
        CancellationToken cancellationToken)
    {
        context.UpdateMiddlewareState<TimingState>(state => state with
        {
            FunctionsSeen = state.FunctionsSeen + 1
        });

        return Task.CompletedTask;
    }
}
```

State updates are immediate: later middleware in the same phase can see them. Do not read state, `await`, and then write a derived value. Keep the read inside the update lambda so the value is based on the current state.

## Harness-Owned Middleware

Middleware can belong to a ToolHarness and use its execution-scoped DI and
configuration while remaining independent of the global agent middleware list.
Choose the activation policy based on when the middleware must exist:

```csharp
// Expansion-gated.
[Collapse("Database operations", Middlewares = [typeof(DbAuditMiddleware)])]
public sealed class DatabaseTools;

// Eager for each accepted input.
[ToolHarnessMiddleware(typeof(DatabaseAuthorizationMiddleware))]
public sealed class DatabaseTools;

// Eager middleware with normal collapsing.
[Collapse("Database operations")]
[ToolHarnessMiddleware(typeof(DatabaseAuthorizationMiddleware))]
public sealed class DatabaseTools;
```

Use `Collapse.Middlewares` for behavior that belongs to the expanded capability.
Use `[ToolHarnessMiddleware]` for authorization, policy, audit, context setup,
or telemetry that must run before the harness expands. Both lists may coexist
on one harness when they contain different types; the deferred group joins the
already-active eager group at expansion.

See [ToolHarness Middleware](tool-harness-middleware.md) for lifecycle hooks,
ordering, configuration, and ownership.

Configurable middleware declares an `[AgentConfig]` config record and takes an `IConfig<T>` handle when the record has `[RunConfig]` members. The generator emits the codec, so no `JsonSerializerContext` is needed:

```csharp
[AgentConfig]
public sealed partial record SearchCacheConfig
{
    [RunConfig(Combine.Replace)] public partial int MaxEntries { get; init; } = 100;
}

[Middleware("searchCache")]
public sealed class SearchCacheMiddleware(IConfig<SearchCacheConfig> config) : IToolHarnessMiddleware
{
    public Task BeforeFunctionAsync(BeforeFunctionContext context, CancellationToken cancellationToken)
    {
        var current = config.For(context);   // this run's effective configuration
        return Task.CompletedTask;
    }
}

[ToolHarnessMiddleware(typeof(SearchCacheMiddleware))]
public partial class SearchHarness;
```

Read `config.For(context)` in run hooks and `config.AgentDefaults` in the constructor and start or stop hooks. The identity and config definition are the same whether the middleware is registered globally or declared by a harness. In a harness, consumers set `config.middlewares[]` entries named `searchCache`; globally, `middlewares[]` entries. Register it in code with `WithMiddleware<SearchCacheMiddleware>(config)` or `ConfigureMiddleware<SearchCacheMiddleware>(config)` on a harness; passing an instance fails, because only the framework can supply the handle. A record with no `[RunConfig]` member is taken directly in the constructor (`SearchCacheMiddleware(SearchCacheConfig config)`), since no run can change it.

Use `OverrideMiddleware<TMiddleware>(...)` when the declared middleware needs an explicit per-execution activation. It replaces the declared middleware at its generated position; it does not append an undeclared middleware.

See [Configure A Tool Harness](../tools/configure-a-tool-harness.md) and [Collapsing And Containers](../tools/collapsing-and-containers.md).

## What Not To Use Middleware For

Do not use middleware as a replacement for a tool. If the model should intentionally choose an action, make it a function or tool harness.

Do not use middleware as a transactional boundary. `OnErrorAsync` observes every
terminal model, function, iteration, turn, input, runtime, and fork failure once,
but it does not roll back side effects and the original failure still propagates.
Caller cancellation remains on the cancellation lifecycle. Application code can
still wrap `RunAsync(...)` when it needs a process-level boundary.

Do not mutate live agent state from function bodies. Function bodies receive a narrow `FunctionExecutionContext`; scheduler-owned state changes belong in middleware hooks.

Do not put irreversible side effects in model streaming wrapper setup. Put them inside the async iterator so they run during enumeration.

Do not overuse `BeforeToolExecutionAsync` for per-function decisions. If only one function should be blocked or overridden, `BeforeFunctionAsync` is the narrower hook.

## Common Errors

**Missing namespace:** `IAgentMiddleware`, typed hook contexts, `FunctionRequest`, `AgentModelTurnRequest`, and `UpdateMiddlewareState<TState>(...)` are in `HPD.Agent.Middleware`.

**Wrong wrapper order:** the first registered wrapper is outermost.

**Forgetting to call the handler:** wrapper hooks must call `handler(request)` unless they intentionally replace execution.

**Returning `null` from a function wrapper:** `WrapFunctionCallAsync` returns `Task<object?>`; call the handler and return its result unless your middleware intentionally supplies an override.

**Putting streaming side effects before the returned iterator:** `WrapModelTurnStreamingAsync` may be called once as a probe and once for real execution.

**Looking for a batch hook:** there is none. `BeforeFunctionAsync` runs for every call, one after another in group order, and a single call is a group of one.
