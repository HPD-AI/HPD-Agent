# Host Profiles And Agents

Host profiles are the deployment and lifecycle boundary for hosted HPD agents. An agent definition
is one identity and configuration inside that boundary.

This distinction matters because one ASP.NET application can host several profiles, and one profile
can run many agents.

## Hierarchy

```text
ASP.NET application
└── host profile: assistant
    ├── AgentRuntime: built once from the default definition and the recipe
    ├── stores configured by the recipe
    ├── default agent: assistant (code)
    ├── agent definition: researcher (stored)
    ├── agent definition: writer (stored)
    └── session: workspace-42
        ├── thread: main
        └── thread: alternative-review
```

## Host Profile

A host profile is created by `AddHPDAgent(...)`:

```csharp
var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithInstructions("You are a helpful assistant.");

builder.Services.AddHPDAgent("assistant", assistant, runtime => runtime
    .WithFileSessionStore("App_Data/assistant/sessions")
    .WithAgentStore(new JsonAgentStore("App_Data/assistant/agents")));
```

The `AgentConfig` is the default agent, registered under the profile name. The
`Action<AgentRuntimeBuilder>` is the runtime recipe: the same `AgentRuntimeBuilder` chain a console
app uses for stores, secrets, permissions, sandbox, shared middleware, and more `AddAgent(...)`
calls. Hosting applies it once and calls `BuildAsync()` to build the profile's one `AgentRuntime`.
Agent settings such as providers, instructions, and harnesses belong on the `AgentConfig`.

The profile owns:

- one `AgentRuntime`, resolved in-process as `HPDAgentHost.Runtime`
- the agent store containing stored definitions
- the session store containing sessions and thread journals
- the content store
- input and event compositions
- provider and runtime policy shared by its agents
- the HTTP authorization and route-prefix boundary configured when mapping it

A recipe without store calls gets in-memory session, agent, and content stores that the runtime
owns. Profiles created with different names have separate agents and stores unless the
application deliberately passes the same store objects to each recipe.

## Agent Definition

An agent definition is an id, an `AgentConfig`, and optional metadata. The display name is the
config's `name`. A stored definition is created with a request such as:

```json
{
  "agentId": "researcher",
  "config": {
    "name": "Researcher",
    "systemInstructions": "Research evidence and cite sources."
  }
}
```

The definition is not a conversation and is not a running agent. The hosted runtime runs it when an
input names its `agentId`.

A profile's default definition comes from `AddHPDAgent(...)`, `AddHPDAgentFromFile(...)`, or
`AddHPDAgentFromConfiguration(...)`. Its id is the profile name, or `default` for the unnamed
profile. Code agents (the default agent, agents the recipe adds with `AddAgent(...)`, and harness
subagents) are read-only over HTTP and are never written to the agent store. Additional
definitions are created through `POST /agents`.

## Runtime Instance

The `AgentRuntime` is the executable object. Each profile has one. A hosted service builds it when
the host starts and disposes it when the host stops, so shared middleware start and stop hooks run
once per process. Each agent is built from its definition the first time it runs, then cached.

That one runtime serves every session and thread. Different threads run concurrently; one thread runs
one input at a time. An input that names another agent id runs that agent on the same runtime, with
the same stores and the same per-thread execution owner. Runtime state such as run queues and live
event bridges belongs to the runtime, not to the reusable definition.

The recipe is applied once, to the runtime. Its shared middleware, stores, secrets, and provider
authentication reach every agent the runtime runs; definition settings such as `WithOpenAI(...)`
belong to the definition they are called on. Nothing in the recipe is written back to the stored
definitions.

## Session And Thread

A session is a persistence-capable workspace that can contain several threads. It is restart-durable
when the profile is configured with a durable session store. A thread is one conversation path
inside that session. A thread has no agent of its own: each input names the agent that runs it, or
runs the default agent, and each execution records the agent that ran it.

Use the same profile for agents that share infrastructure but have different roles. They share the
profile's routes, and an input selects one by id:

```json
{ "text": "Review the draft.", "agentId": "reviewer" }
```

Use separate profiles when the agents need different storage, security policy, route boundaries, or
operational ownership:

```csharp
builder.Services.AddHPDAgent("internal", internalAgent, internalRecipe);
builder.Services.AddHPDAgent("customer", customerAgent, customerRecipe);

app.MapGroup("/api/internal").MapHPDAgentRuntimeApi("internal");
app.MapGroup("/api/customer").MapHPDAgentRuntimeApi("customer");
```

There is no fixed small limit on the number of profiles. Treat each profile as an isolation and
resource-management boundary rather than a synonym for one agent.

## Related Pages

- [ASP.NET Core Hosting](../guides/hosting/aspnet-core.md)
- [Stored Agent Definitions](../guides/hosting/stored-agent-definitions.md)
- [Sessions, Threads, And Events](sessions-threads-and-events.md)
- [The Runtime And Its Agents](runtime-and-agents.md)
