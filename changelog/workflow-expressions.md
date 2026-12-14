# Workflow conditions are expressions

This pre-1.0 change replaces HPD-Graph's condition types with expressions. An edge's `when`, and a node approval's
condition, is an expression: an operator applied to arguments, with values read through `${path}` references. It is
breaking; there are no aliases, and a workflow file written with the old condition form does not load.

See [Routing and answers](../guides/workflows/routing-and-answers.md).

## What is gone

| Removed | Use instead |
| --- | --- |
| `when: { type: FieldEquals, field: handoff_target, value: billing }` and the other condition types | `when: { equals: [ "${handoff_target}", billing ] }`. Every former condition type is an operator. |
| The `condition` key on an edge | `when`. |
| `Edge.Condition`, `EdgeCondition`, `ConditionType`, `ConditionConfig`, `ConditionKindConfig` | `Edge.When` (an expression), `Edge.Upstream` (`UpstreamRule`: `OneSuccess`, `AllDone`, `AllDoneOneSuccess`) and `Edge.IsDefault`. Both `When` and `Upstream` must hold. `EdgeConfig`, `NodeApproval` and `NodeApprovalConfig` take the same members. |
| `IGraphCondition`, `GraphConditionContext` | `IGraphFunction`: a function with an `OperatorDescriptor`, called in an expression by name like an operator. A function that returns a boolean is a condition. |
| `AddWorkflowCondition(IGraphCondition)` | `AddWorkflowFunction(IGraphFunction)`. |
| `ConditionEvaluator` | None. Edges and approvals are evaluated as expressions. |
| `WithUpstreamCondition` | `WithUpstream`, which keeps the edge's condition. |
| `{"path": ...}` and `{"item": ...}` reference objects | `"${path}"` and `"${item.field}"` strings. |
| `EdgeConditionFailedEvent.ActualValue`, `ExpectedValue` | None. |

The C# helpers keep their names: `WhenEquals`, `WhenContains` and the other `When*` methods build expressions.

## Behaviour that changed

- **A failing condition stops the run.** An expression that fails, such as a comparison of a missing value, stops the
  run with its error code. Before, a failed condition counted as false and the edge was not followed.
- **Expressions are checked before anything runs.** A graph's expressions are checked when it is loaded, and again
  against the registered functions before the first node runs. A name that is not a built-in operator is read as a
  function, so a function that was not registered is an error at the start, not halfway through.
- **A key with a dot in it** is no longer found by a dotted path. Write `${meta["content-type"]}` or `${a["b.c"]}`.
- **Text with references in it** is a template: `"Hello ${name}"` joins its parts. A string that is exactly
  `"${path}"` passes the value with its type. `$${` writes a literal `${`.

## Functions

```csharp
var runtime = await new AgentRuntimeBuilder()
    .AddAgent("triage", triage, isDefault: true)
    .AddWorkflowFunction(new RiskAbove())   // called as { "riskAbove": [ "${score}", 7 ] }
    .AddWorkflow(graph)
    .BuildAsync();
```

A function must answer without side effects, because it may be called more than once for the same edge. One that
reads the clock or a random source declares `IsDeterministic` false; a resumed run then reads the result recorded in
the execution journal instead of calling it again.

## New in the same release

- **Join mode.** A node built with `JoinAllSucceeded()` (or `WithJoin(NodeJoin.AllSucceeded)`) runs only when every
  node it depends on succeeded. If one failed or was skipped, the node is skipped with `SkipReason.DependencyFailed` or
  `DependencySkipped`, and a `NodeSkippedEvent` names the dependency. Without it, a node still runs as before.
- **Loops on an unchanged output.** A loop edge is followed only when its source's output changed since the last pass.
  `FollowUnchangedOutput()` on the edge (`followUnchangedOutput: true` in a file) follows it whenever its condition
  holds, for polling loops.
- **Loop delays apply.** A loop edge's delay was not waited out before; it is now, and a run suspended during the
  delay resumes after it.
