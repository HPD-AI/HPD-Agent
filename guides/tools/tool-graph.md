# ToolGraph

ToolGraph gives the model one extra tool, `execute_tool_graph`. The tool takes a plan: a list of tool calls with the data that flows between them. The model writes the plan once, HPD checks it, and then runs it without a model round trip between the steps.

Use it when a task needs many tool calls that depend on each other, such as search, filter, comment on each result, then notify. Without ToolGraph each of those is a separate model turn.

Every step of a plan is an ordinary tool call. It goes through the same permissions, middleware and events as a call the model makes directly. The model decides when a plan is worth writing and when to call a tool on its own. HPD adds no system prompt guidance that tells it to prefer plans.

## Turn It On

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;

var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithToolHarness<IssueTools>()
    .WithToolGraph();
```

`WithToolGraph()` uses the defaults below. Pass a function to change settings:

```csharp
var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithToolHarness<IssueTools>()
    .WithToolGraph(g => g with
    {
        MaxSteps = 32,
        Timeout = TimeSpan.FromMinutes(10)
    });
```

The callback receives the current settings and returns the settings to use. Calling `WithToolGraph` again changes what is already set.

```json
{
  "name": "assistant",
  "toolGraph": { "maxSteps": 32, "timeout": "00:10:00" }
}
```

An agent without a `toolGraph` section has no `execute_tool_graph` tool. A tool of your own may not use that name while ToolGraph is on.

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `MaxSteps` | `64` | The most steps one plan may have. Steps inside groups, branches and fallbacks count. An `each` step counts once, however many items it has. |
| `MaxConcurrency` | `4` | The most steps that run side by side. A plan or step may ask for less, never more. |
| `Timeout` | 30 minutes (`ToolGraphConfig.DefaultTimeout`) | The ceiling for how long one plan may run. A plan that sets no `timeout` gets 5 minutes, or this ceiling if it is lower. A `timeout` above the ceiling is refused. |
| `CountApprovalWaits` | `false` | Whether time spent waiting for an approval counts against the plan's clock. See [Permissions And Approvals](#permissions-and-approvals). |
| `AllowBackground` | `true` | Whether the model may run a plan in the background. See [Background Plans](#background-plans). |
| `FullSchema` | `false` | Whether the model sees the complete plan schema. See [Choose A Schema Size](#choose-a-schema-size). |
| `IncludeMathOperators` | `false` | Whether plans may use the 32 math operators (powers, trigonometry, bit and integer operations). |
| `ExcludedTools` | none | Tool names a plan may not call. `execute_tool_graph` and `Parent` are always excluded. |

Every number must be positive, and `ExcludedTools` may not contain empty names. Agent validation reports a bad setting by name, such as `ToolGraph.MaxSteps must be positive.`

`FullSchema`, `IncludeMathOperators` and `AllowBackground` shape the tool the model sees, so they are fixed when the agent is built.

### Override Limits For One Run

A run can change the three limits:

```csharp
await runtime.RunAsync("Triage the open login issues.", runConfig: new AgentRunConfig
{
    ToolGraph = new ToolGraphRunPolicy
    {
        MaxSteps = 8,
        MaxConcurrency = 2,
        Timeout = TimeSpan.FromMinutes(2)
    }
});
```

In JSON the same override is the `toolGraph` member of the run configuration:

```json
{ "toolGraph": { "maxSteps": 8, "maxConcurrency": 2, "timeout": "00:02:00" } }
```

A member left `null` keeps the agent's value. `ToolGraphRunPolicy` has only `MaxSteps`, `MaxConcurrency` and `Timeout`; the other settings belong to the agent. Setting `ToolGraph` on a run of an agent that does not use ToolGraph is refused before any model call with the code `toolgraph_not_configured`. The tool description shows the agent's `MaxSteps`, fixed when the agent is built, so a lower `MaxSteps` for one run is enforced but not shown to the model. A run's limits also reach the subagents of that run that use ToolGraph. A subagent that does not use ToolGraph ignores them.

## Register Host Functions

Plans can call the built-in operators. To add your own, implement `IGraphFunction` and register it on the runtime builder. Every ToolGraph agent of the runtime can then use it in conditions, values and data steps.

```csharp
using System.Text.Json;
using HPD.Graph.Abstractions.Expressions;

public sealed class SeverityRankFunction : IGraphFunction
{
    public OperatorDescriptor Descriptor { get; } = new(
        Name: "severityRank",
        Category: OperatorCategory.Function,
        MinArity: 1,
        MaxArity: 1,
        Operands: [ExpressionTypes.Text],
        Result: ExpressionTypes.Number,
        Approximate: false,
        AcceptsMissing: false,
        Symbol: null,
        Description: "Rank of a severity name: 1 for low up to 4 for critical.",
        Options: [],
        PerItem: [],
        Fields: []);

    public JsonElement Invoke(GraphFunctionContext context)
    {
        var rank = context.Arguments[0].GetString() switch
        {
            "low" => 1,
            "medium" => 2,
            "high" => 3,
            "critical" => 4,
            _ => 0
        };
        return JsonSerializer.SerializeToElement(rank);
    }
}
```

```csharp
await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .WithToolGraphFunction(new SeverityRankFunction())
    .BuildAsync();
```

A plan then writes `{"gte": [{"severityRank": ["${item.severity}"]}, 3]}`. The function appears in the tool description and in the schema.

The name may not be a built-in operator's, an operator option's or another registered function's. `WithToolGraphFunction` throws an `ArgumentException` for a clash or a descriptor that is not valid, so the mistake shows at build time, not in the first plan. A function should have no side effects and give the same answer for the same arguments, unless it sets `IsDeterministic` to `false`.

## Choose A Schema Size

The model needs to know what a plan looks like. There are two sizes of input schema:

| Schema | What the model sees | Cost |
| --- | --- | --- |
| Minimal (default) | The plan as plain JSON: `steps`, `maxConcurrency`, `timeout`. The tool description explains the plan language, and the plan check validates it. | Fewest tokens |
| Full (`FullSchema = true`) | The complete schema: every step kind and field, every enabled operator and every host function. | More tokens, more accuracy |

Full is refused for agents on the `google-ai` provider. Building such an agent fails with:

```text
ToolGraph.FullSchema is true, but the google-ai provider cannot process the full plan schema (Gemini answers 500 "schema is too complex to process"). Set ToolGraph.FullSchema to false to use the minimal schema.
```

Provider acceptance of the ToolGraph schema has been tested against a live provider only for Gemini: Full is refused and Minimal works. For other providers, test your own agent before relying on either size.

## Result Shapes Are Required

A plan refers to fields of results before the tools run, for example `${open.items}`. The model and the plan check can only do that if they know each tool's result shape. So an agent with ToolGraph shows the `Returns:` line of every tool, as described in [Show Result Shapes](show-result-shapes.md).

You do not need to set anything: `ShowResultShape` defaults to on when ToolGraph is on. Setting it to `false` is an error. The agent fails validation, and a run that sets `ShowResultShape = false` is refused with the code `result_shapes_required`.

A tool that declares no result shape shows `Returns: unknown`. A plan can pass its result along whole, but a path into it, such as `${raw.id}`, fails plan checking with `unknown_shape`.

## A Worked Example

Three small tools:

```csharp
using HPD.Agent;

public sealed record Issue(string Id, string Title, string Severity);
public sealed record IssuePage(IReadOnlyList<Issue> Items, int Total);
public sealed record Receipt(string Id);

public sealed class IssueTools
{
    [AIFunction(ReadOnly = true)]
    [AIDescription("Search open issues by text.")]
    public IssuePage SearchIssues([AIDescription("Text to search for.")] string query) =>
        new([new("i1", "Login fails", "high"),
             new("i2", "Typo on the home page", "low"),
             new("i3", "Session expires early", "critical")], 3);

    [AIFunction]
    [AIDescription("Add a comment to an issue.")]
    public Receipt AddComment(string id, string text) => new(id);

    [AIFunction]
    [AIDescription("Post a message to the team channel.")]
    public Receipt NotifyTeam(string message) => new("team");
}
```

```csharp
var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithToolHarness<IssueTools>()
    .WithToolGraph();

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Comment on the urgent login issues and tell the team if there are several.");
Console.WriteLine(result.Text);
```

`SearchIssues` is marked `ReadOnly = true`. A tool that is not marked read-only is treated as one that changes state. Steps that change state run one at a time, in plan order. Read-only steps that do not depend on each other run together.

Asked for that task, the model might send this plan:

```json
{
  "steps": [
    { "id": "open", "call": "SearchIssues", "args": { "query": "login" } },
    {
      "id": "urgent",
      "from": "${open.items}",
      "filter": { "in": ["${item.severity}", ["high", "critical"]] },
      "take": 2
    },
    {
      "id": "noted",
      "each": "${urgent}",
      "as": "issue",
      "call": "AddComment",
      "args": { "id": "${issue.id}", "text": "Triaged: ${issue.title}" },
      "show": ["id"]
    },
    {
      "choose": [
        {
          "when": { "gte": [{ "length": ["${urgent}"] }, 2] },
          "steps": [
            { "id": "notify", "call": "NotifyTeam", "args": { "message": "Several urgent issues" } }
          ]
        },
        { "otherwise": true, "steps": [] }
      ]
    }
  ]
}
```

With the default `AllowBackground = true` the model sends the plan inside an envelope, `{ "arguments": <plan> }`. A bare plan without the `arguments` envelope is refused with the error `invalid_invocation_envelope`, and nothing runs. See [Background Plans](#background-plans).

HPD checks the plan, runs `SearchIssues`, reshapes its result, calls `AddComment` once per urgent issue, and takes the branch whose condition holds. The model receives one result:

```json
{
  "status": "completed",
  "steps": [
    { "id": "open", "status": "succeeded" },
    { "id": "urgent", "status": "succeeded" },
    {
      "id": "noted",
      "status": "succeeded",
      "iterations": { "count": 2, "succeeded": 2, "failed": [] },
      "output": [{ "id": "i1" }, { "id": "i3" }]
    },
    { "index": 3, "status": "succeeded", "branch": 0 },
    { "id": "notify", "status": "succeeded" }
  ],
  "schedule": { "waves": [ ... ] }
}
```

Only what `show` selects comes back as `output`. The 3 issues from `SearchIssues` never go back to the model. The result also carries a `schedule` that lists which steps ran together; it is left out here. The [plan reference](../../reference/tool-graph-plan.md) describes every field.

If the plan is not valid, nothing runs. The model gets a list of errors it can fix, and often a corrected plan to send back:

```json
{
  "errors": [
    {
      "code": "unknown_tool",
      "path": "steps[0].call",
      "message": "'SearchIssue' is not an available tool.",
      "hint": "Use the exact name of an available tool."
    }
  ]
}
```

A corrected plan is never run for the model. It has to send it again.

## Permissions And Approvals

The `execute_tool_graph` call asks for no permission of its own. Each step asks like any call to that tool. A step whose tool requires approval raises a permission request, and the plan carries on with the steps that do not depend on it while it waits.

See [Permissions Middleware](../middleware/permissions.md) for how requests are answered.

- A denied step fails with the denial code, such as `permission_denied`. Steps that depend on it are skipped.
- A rejection that interrupts the whole turn ends the plan: the result has status `cancelled` and reason `interrupted`, and steps that have not started are `not_run`.
- While any step waits for an approval, the plan's clock is paused. A person who answers slowly does not time the plan out. Set `CountApprovalWaits = true` to count the wait against the plan's time.
- The per-call function timeout of a step's tool does not count the wait either. It times only the tool body.
- When a plan ends, approvals it still has pending are cancelled and those steps do not run. A step cut that way fails with the message `plan ended while waiting for approval`.

## Timeouts And Cancellation

A plan has one clock, its `timeout`, and each step may have its own.

- The plan's clock stops all running steps when it runs out. Steps that finished keep their results, running steps fail with the code `timeout`, steps that never started are `not_run`, and the result carries the reason `timeout`.
- The outer `execute_tool_graph` call is exempt from the per-call function timeout, so a plan can run longer than a single call may. Each step keeps the function timeout of its tool.
- Cancelling the run cancels the plan. The running steps fail as `cancelled` and the overall status is `cancelled`.

## Background Plans

With `AllowBackground = true` the model can choose, per call, to run a plan in the background. It sends an envelope:

```json
{
  "arguments": { "steps": [ ... ] },
  "invocation": { "mode": "background" }
}
```

The call returns a receipt at once and the turn goes on. The plan runs as a background operation. An envelope with `"mode": "synchronous"`, or with no `invocation`, runs the plan during the turn. An invalid plan is returned as errors even when the model asked for the background.

When the plan finishes, its result reaches the model as a notification: a hidden assistant call to `agent_operation_result` and its tool result, delivered at the next safe point of a running turn, or queued as new work. The result is whole and not cut for size, in the same form a foreground plan returns it. See [Agent Operations, Background Work, And Notifications](../../concepts/background-tasks-and-notifications.md).

While a step of a background plan waits for an approval, the operation shows the provider status `InputRequired`. Cancelling the operation cancels the plan: running steps get a cancellation, and steps that have not started do not run.

With `AllowBackground = false` the tool takes the plan itself, with no envelope and no `invocation` field, and the tool description says nothing about the background. The tool is then synchronous only, and every plan runs inline.

## Resume After A Crash

A plan that runs as a background operation is durable. HPD journals it as it goes, so a restart does not start it again from the beginning.

What is kept: the plan, the effective limits, the result of every step that finished, which calls had started, the plan's active running time, and the branch, iteration count and fallback state of steps still in progress.

When the process comes back and the thread is loaded again, with `runtime.RestoreThreadAsync(sessionId, threadId)` or a run on that thread, the plan carries on:

- Steps that finished are not run again. Their results feed the steps after them.
- A step that was running and whose tool is marked `Replay = ReplayPolicy.Idempotent` runs again as a new attempt.
- A step that was running and whose tool is not idempotent is not run again. It settles `effect_unknown`, with the same code in `error`, because the call may have taken effect. Steps that depend on it are skipped, unless it has `onError: "continue"`.
- A step whose call never started runs, whatever its tool.
- An approval that was pending is asked again.
- The plan gets the running time it had left. Time the process was down and time spent waiting for approvals do not count.

Some plans are not resumed:

- A foreground plan. It lives inside a model turn and ends with it.
- A plan that ended, was cancelled, or timed out.
- A plan that a graceful shutdown cancels. The runtime lets running operations finish for the configured drain time, then asks them to cancel.

The journals live in a `toolgraph` folder inside the store's directory when the runtime uses `WithFileSessionStore(path)`. With any other session store they are kept in memory, so a plan survives a runtime rebuilt over the same store object but not a process restart. HPD does not remove the journals of plans that have finished.

Mark a tool that is safe to repeat with `Replay`:

```csharp
[AIFunction(ReadOnly = true, Replay = ReplayPolicy.Idempotent)]
public IssuePage SearchIssues(string query) => ...
```

`ReadOnly` and `Replay` are separate declarations. A read-only tool is not automatically declared safe to repeat, and an idempotent tool may still change state.

## Large Results

Nothing in the plan runtime cuts a result. `ToolOutputConfig.MaxInlineResultBytes` is `null` by default, so neither a step's result nor the plan's result has a size limit unless you set one. A foreground result above a limit you set becomes a `tool_output_too_large` error.

A step's full result stays inside the plan, where later steps can filter and reshape it. Only fields chosen with `show` go back to the model.

A tool that marks a property with `[Offload]` returns a content reference for it. The plan receives that reference like any other value. The plan does no offloading of its own.

## Observe A Plan

ToolGraph adds no event types of its own. Each step is an ordinary call, so middleware sees it. A step's `InvocationIdentity` has a `Plan` link with the plan id, the step id, the item id for an `each` step, and the attempt number. `ParentInvocationId` is the invocation of the `execute_tool_graph` call. The outer call has no `Plan` link.

```csharp
using HPD.Agent.Middleware;

public sealed class PlanStepLog : IAgentMiddleware
{
    public Task BeforeFunctionAsync(BeforeFunctionContext context, CancellationToken cancellationToken)
    {
        var call = context.Group.Current;
        if (call.Identity.Plan is { } plan)
            Console.WriteLine($"{call.FunctionName}: step {plan.StepId} of plan {plan.PlanId}, attempt {plan.Attempt}");
        return Task.CompletedTask;
    }
}
```

The steps of one layer of a plan arrive as one group of kind `PlanLayer`. The items of an `each` step arrive as groups of kind `EachItems`.

## Cost

The tool description is the plan language. With the default settings it is about 9.8 KB, roughly 3,500 Gemini tokens, and it is sent with every request of an agent that has ToolGraph, whether or not the model writes a plan. It grows with `IncludeMathOperators` and with each host function, and it follows `MaxSteps`.

In HPD's Gemini evaluation, a plan paid for itself at roughly 8 or more dependent model calls, or at roughly 7,000 or more tokens of intermediate data that would otherwise go back to the model. For one or two simple calls the description costs more than the plan saves.

HPD does not tell the model when to use a plan. The model chooses between a direct call, several direct calls in one turn, and a plan of one or more steps.

## Limits And Gotchas

- A plan may call only the tools the model could call at that moment. A tool behind a collapsed container is not one of them yet. The plan is rejected with `replan_required`, HPD expands the container, and the model has to write the plan again. See [Collapsing And Containers](collapsing-and-containers.md).
- Tools that are not declared `ReadOnly` run one at a time. This includes MCP tools and other external tools, which are always treated as changing state.
- A repeat with a `delay` of 30 seconds or more ends a foreground plan as `suspended`, because it cannot wait inside the turn. A background plan waits it out.
- The `notices` field of a result exists but this version never fills it.
- A plan cannot call `execute_tool_graph` or `Parent`, or a tool in `ExcludedTools`. The error is `excluded_tool`.
- The steps of a plan never run in the background, even when the plan itself does. A step always runs as a normal step inside the plan and gives its real result, even if its tool only runs in the background or the step sets `invocation.mode` to `background`. Nothing is rejected, and no separate operation is started for a step.
- A plan the checker can repair is still not run. The model pays a round trip to resend it.
- Provider acceptance of the schemas is untested except for Gemini, as described in [Choose A Schema Size](#choose-a-schema-size).

## See Also

- [ToolGraph Plan Reference](../../reference/tool-graph-plan.md): the plan language, operators, result fields and error codes.
- [Show Result Shapes](show-result-shapes.md)
- [Collapsing And Containers](collapsing-and-containers.md)
- [Permissions Middleware](../middleware/permissions.md)
- [Agent Operations, Background Work, And Notifications](../../concepts/background-tasks-and-notifications.md)
- [Tools, Functions, And Harnesses](../../concepts/tools-functions-and-harnesses.md)
