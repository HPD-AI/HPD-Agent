# Routing and answers

## Conditions and loops

An edge can carry a condition on its source's outputs. A plain agent node has one output, `answer`.

```csharp
.From("review").To("write").WhenContains("answer", "revise").Done()
```

In a workflow file, the same condition is an [HPD-Graph expression](../../changelog/workflow-expressions.md):

```yaml
- { from: review, to: write, when: { contains: [ "${answer}", revise ] } }
```

An edge back to an earlier node makes a loop. The node it returns to receives what sent it back. A loop edge is
followed only when the output of its source changed since the last pass; `FollowUnchangedOutput()` on the edge
follows it whenever its condition holds.

## Structured answers

```csharp
.AddAgent("research", "researcher", node => node.StructuredOutput<Files>(serializerOptions: options))
```

Each property of the answer is an output that conditions, templates, and maps can read. `StructuredOutput` uses the
provider's JSON schema format, or a tool with `StructuredOutputMode.Tool`. `UnionOutput` lets the agent answer with one
of several shapes, and adds `matched_type`.

## Handoffs

```csharp
.AddAgent("triage", "triage", node => node
    .Handoff("billing", "Questions about money")
    .Handoff("support", "Everything else"))
.From("triage").To("billing").WhenEquals("handoff_target", "billing").Done()
.From("triage").To("support").WhenEquals("handoff_target", "support").Done()
```

Each target needs a conditional edge.

## Maps and sub-graphs

```yaml
review:
  map: { over: $nodes.research.names, each: { agentId: reviewer }, maxParallel: 4 }
```

A map runs its graph once for each item, each with its own threads, and passes on every result. `onError` says whether a
failed item fails the run. `AddSubGraphNode` runs another graph as one node.

## Approvals

```csharp
.AddAgent("draft", "writer", node => node.RequiresApproval("Publish this?"))
```

The node runs, then the workflow waits until a person answers.

```csharp
runtime.Subscribe<WorkflowApprovalRequestedEvent>(async request =>
    await runtime.RunAsync(request.Approve()));   // or request.Reject("why")
```

A rejected node is skipped. Without a timeout the workflow waits indefinitely.

This is the node's own gate, asked after the node ran. It is separate from the agent's tool permissions: a tool that asks for
permission inside the node asks as it does anywhere, and the workflow does not switch that on or off. To let the gate pass
without asking anyone, pass `autoApprove: true` (`approval: { autoApprove: true }` in a file). The workflow then publishes
`WorkflowApprovalAutoApprovedEvent` so the pass is on record. An auto-approving gate has no timeout.

An agent's tool permission prompts come from threads beneath the run's root thread. Observe the root with
`hierarchy=threadAndDescendants` to see them.
