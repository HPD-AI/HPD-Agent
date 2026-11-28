# Stored Agent Definitions

Stored agent definitions are agent identities a hosted application creates at runtime, beside the
definitions declared in code. A runtime route `agentId` must resolve to the default agent, a
harness subagent declared in code, or a stored definition; an unknown id returns `404`.

The stored definition is not the running conversation. It tells the hosted runtime how the agent
with that id answers. Session and thread routes then select the durable conversation path, and
input routes run that agent on the same runtime in the `agentId + sessionId + threadId` scope.

## Host Profiles And Definitions

A **host profile** is one `AddHPDAgent(...)` registration. It hosts one `Agent`, built from the
profile's default definition and builder recipe, with the session store, agent store, and content
store the recipe configures. That runtime knows every definition in its agent store:

```text
host profile: assistant
├── default agent: assistant (code)
├── agent definition: researcher (stored)
├── agent definition: writer (stored)
└── agent definition: reviewer (stored)
```

- the `AddHPDAgent(...)` registration name selects the host profile
- the `AgentConfig` passed to `AddHPDAgent(...)` is the default agent
- the default agent's id is the registration name unless the recipe calls `WithAgentId(...)`
- the recipe's `WithAgentStore(...)` selects where stored definitions live; without it they are in memory
- additional definitions are created through `POST /agents`

Use [Host Profiles And Agents](../../concepts/host-profiles-and-agents.md) when deciding whether a
new requirement needs another agent definition or another isolated profile.

## Definition Routes

| Operation | Route | Body | Success |
| --- | --- | --- | --- |
| Create definition | `POST /agents` | `CreateAgentRequest` | `201 StoredAgentDto` |
| List definitions | `GET /agents` | none | `200 List<AgentSummaryDto>` |
| Get definition | `GET /agents/{agentId}` | none | `200 StoredAgentDto` |
| Update definition | `PATCH /agents/{agentId}` | `UpdateAgentRequest` | `200 StoredAgentDto` |
| Delete definition | `DELETE /agents/{agentId}` | none | `204` |

Create and update validate the supplied `AgentConfig`. `POST /agents` requires an explicit
`agentId`; an id that already exists, in code or in the store, returns `409 AgentAlreadyExists`.

## Code-Owned And Stored Definitions

`GET /agents` lists both kinds of definition, code-owned first:

- code-owned definitions are the default agent and harness subagents declared in code. Their
  `source` is `AgentDefinitionSource.Code`, `isEditable` is `false`, and `createdAt` and
  `updatedAt` are null.
- stored definitions live in the agent store. Their `source` is `AgentDefinitionSource.Stored`
  and `isEditable` is `true`.

Updating or deleting a code-owned id returns `409 AgentDefinitionReadOnly`. Change those
definitions in code.

Updates use optimistic concurrency. If the stored definition changes between the read and the
write, the update returns `409 AgentDefinitionConcurrencyConflict`; refresh and retry.

In-process, the same operations are on `agent.Definitions`:

```csharp
var definitions = host.Agent.Definitions;

await definitions.CreateAsync("writer", new AgentConfig
{
    SystemInstructions = "Write clear, short drafts."
});

var all = await definitions.ListAsync();
var writer = await definitions.GetAsync("writer");
await definitions.UpdateAsync("writer", updatedConfig, expected: writer);
await definitions.DeleteAsync("writer");
```

Passing `expected` makes the in-process update optimistic too: it throws
`AgentStoreConcurrencyException` when the stored definition changed after it was read. Creating,
updating, or deleting a code-owned id throws `InvalidOperationException`.

`AgentConfig` is mutable, so copy a definition before changing it. `Clone()` returns an
independent copy of the definition's data:

```csharp
var writer = await definitions.GetAsync("writer");
var updated = writer!.Config.Clone();
updated.SystemInstructions = "Write clear, short drafts with a summary first.";
await definitions.UpdateAsync("writer", updated, expected: writer);

// A new agent based on an existing one.
await definitions.CreateAsync("editor", writer.Config.Clone());
```

Members marked `[JsonIgnore]` hold runtime objects rather than definition data and are not
copied.

Core validation enforces structural validity, such as positive turn counts, nonnegative
delays, valid URIs, and unique names. It does not impose fixed upper limits on operating
budgets such as turns, retries, or circuit-breaker thresholds. An application that protects
shared compute, billing, or availability sets runtime limits with
`WithDefinitionValidationLimits(...)` in the recipe. The runtime then applies them to every
definition it builds or writes: the default definition at startup, code-declared and stored
definitions, and definitions created or updated over HTTP or through `agent.Definitions`. Omit
the limits when the agent definition should own those choices.

```csharp
builder.Services.AddHPDAgent("assistant", definition, agent => agent
    .WithDefinitionValidationLimits(new AgentConfigValidationLimits
    {
        MaximumAgenticIterations = 50,
        MaximumRetries = 10
    }));
```

A definition that breaks a limit is refused with `400` and the error list over HTTP, and with
`ValidationException` in-process.

## Summary Versus Full Definition

`AgentSummaryDto` is intended for list views and omits the full config. `StoredAgentDto` includes the stored config and metadata for detail/editing views.

Use the list route for catalogs and the detail route when you need to inspect or edit the definition.

## Create And Update Bodies

Create accepts:

```json
{
  "agentId": "support-assistant",
  "config": {
    "clients": {
      "chat": {
        "provider": {
          "key": "openai"
        },
        "modelName": "gpt-5-mini"
      }
    }
  },
  "metadata": {
    "team": "support"
  }
}
```

Update accepts a patch. Omitted sections stay unchanged; `metadata` replaces the metadata, and
`clearMetadata: true` clears it:

```json
{
  "config": {
    "clients": {
      "chat": {
        "provider": {
          "key": "openai"
        },
        "modelName": "gpt-5-mini"
      }
    }
  }
}
```

Keep provider setup aligned with the provider docs. Chat model configuration lives under `clients.chat`.

## Shared Runtime Customization

The builder recipe passed to `AddHPDAgent(...)` is not part of a stored definition. Hosting applies
it once to build the hosted runtime:

```csharp
builder.Services.AddHPDAgent("assistant", definition, agent =>
    agent.WithOpenAI(model: "gpt-5-mini"));
```

Nothing in the recipe is written back into `/agents`. Middleware, stores, secrets, and provider
authentication registered in the recipe belong to the runtime and reach every agent it runs.
Settings that shape a definition, such as `WithOpenAI(...)` or `WithInstructions(...)`, apply to
the default agent only. Each stored definition selects its own chat model under `clients.chat`.

## Updates And Running Threads

An updated stored definition takes effect on that agent's next run. A deleted definition is not
recreated by runtime resolution; later inputs naming it return `404`.

This is important for hosted UIs: a successful update does not mutate an already active thread execution in place, but it does affect the next run of that agent.
