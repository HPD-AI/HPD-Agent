# Host Profiles And Agents

Host profiles are the deployment and lifecycle boundary for hosted HPD agents. An agent definition
is one identity and configuration inside that boundary.

This distinction matters because one ASP.NET application can host several profiles, and one profile
can run many agents.

## Hierarchy

```text
ASP.NET application
└── host profile: assistant
    ├── hosted Agent: built once from the default definition and the recipe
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
builder.Services.AddHPDAgent(
    "assistant",
    new AgentConfig { SystemInstructions = "You are a helpful assistant." },
    agent => agent
        .WithOpenAI(model: "gpt-5-mini")
        .WithFileSessionStore("App_Data/assistant/sessions")
        .WithAgentStore(new JsonAgentStore("App_Data/assistant/agents"), persistOnBuild: false));
```

The `AgentConfig` is the default agent. The `Action<AgentBuilder>` is the builder recipe: the same
chain a console app uses for providers, permissions, sandbox, harnesses, middleware, and stores.
Hosting applies it once to build the profile's one hosted `Agent`.

The profile owns:

- one hosted `Agent`, resolved in-process as `HPDAgentHost.Agent`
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

An agent definition is a stored record containing an `agentId`, display name, `AgentConfig`, and
optional metadata:

```json
{
  "agentId": "researcher",
  "name": "Researcher",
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
profile, unless the recipe calls `WithAgentId(...)`. The default agent and harness subagents are
code-owned and read-only over HTTP. Additional definitions are created through `POST /agents`.

## Agent And Runtime Instance

The built `Agent` is the executable runtime object. Each profile has one. A hosted service builds it
when the host starts and disposes it when the host stops, so middleware start and stop hooks run
once per process.

That one agent serves every session and thread. Different threads run concurrently; one thread runs
one input at a time. An input that names another agent id runs that agent on the same runtime, with
the same stores and the same per-thread execution owner. Runtime state such as run queues and live
event bridges belongs to the runtime, not to the reusable definition.

The recipe is applied once, to the hosted agent. Its middleware, stores, secrets, and provider
authentication reach every agent the runtime runs; definition settings such as `WithOpenAI(...)`
apply to the default agent. Nothing in the recipe is written back to the stored definitions.

## Session And Thread

A session is a persistence-capable workspace that can contain several threads. It is restart-durable
when the profile is configured with a durable session store. A thread is one conversation path
inside that session. The thread may carry a default agent id for continuation, while runtime routes
still include the agent id selected for the execution.

Use the same profile for agents that share infrastructure but have different roles:

```text
/api/agents/researcher/...
/api/agents/writer/...
/api/agents/reviewer/...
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
- [Agent Builder And Agent](agent-builder-and-agent.md)
