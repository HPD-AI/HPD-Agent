# ASP.NET Core Hosting

HPD Agent hosting exposes sessions, threads, stored agent definitions, authoritative runtime state, input submission, resumable committed events, content, and middleware response endpoints through ASP.NET Core minimal APIs.

The core hosting model is:

```text
AddHPDAgent(...) registers a hosted agent: a default definition plus a builder recipe
MapHPDAgent(...) maps the complete HTTP surface for that agent
MapHPDAgentRuntimeApi(...) maps the application runtime surface
MapHPDAgentClientToolProvidersApi(...) maps client-tool attachment routes
MapHPDAgentAdministrationApi(...) maps stored definitions and administration
agentId + sessionId + threadId selects a runtime scope inside the hosted agent
```

`AddHPDAgent(definition, configure)` takes two things. `definition` is an `AgentConfig`: the
default agent. `configure` is an `Action<AgentBuilder>`: the same builder recipe a console app
uses for providers, permissions, sandbox, harnesses, middleware, and stores. Hosting applies the
recipe once to build one hosted `Agent`, which serves every session and thread of that
registration. Additional definitions can be created through the administration API.

Use [Host Profiles And Agents](../../concepts/host-profiles-and-agents.md) for the lifecycle
difference between the hosted agent, a stored definition, a session, and a thread.

## Minimal Setup

```csharp
using HPD.Agent;
using HPD.Agent.AspNetCore;
using HPD.Agent.Providers.OpenAI;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHPDAgent(
    "assistant",
    new AgentConfig
    {
        SystemInstructions = "You are a concise helpful assistant."
    },
    agent => agent.WithOpenAI(model: "gpt-5-mini"));

var app = builder.Build();

app.MapGroup("/hpd").MapHPDAgentRuntimeApi("assistant");

app.Run();
```

When the host starts, hosting builds the `assistant` agent from the definition and the recipe.
Its agent id is `assistant`. This maps the application-facing session, thread, content, streaming,
runtime-state, execution, middleware-response, event-catalog, and input-catalog routes.

The default agent can also come from a file or from configuration:

```csharp
// JSON or YAML, read at startup.
builder.Services.AddHPDAgentFromFile("assistant", "agents/assistant.yaml",
    agent => agent.WithOpenAI(model: "gpt-5-mini"));

// Bound from an IConfiguration section.
builder.Services.AddHPDAgentFromConfiguration("assistant",
    builder.Configuration.GetSection("Agent"),
    agent => agent.WithOpenAI(model: "gpt-5-mini"));
```

Each registration method has an unnamed overload. The unnamed registration's agent id is
`default`, and `MapHPDAgent()` maps it.

## Route Prefix

Compose the prefix with normal ASP.NET routing:

```csharp
var hpd = app.MapGroup("/api/hpd");
hpd.MapHPDAgentRuntimeApi("assistant");
```

With this prefix, a sessions request becomes `POST /api/hpd/sessions`.

`MapHPDAgent(...)` is the complete composite mapping. It includes the runtime, client-tool, and
stored-definition surfaces. Its `HPDAgentEndpointOptions` overload sets a `RoutePrefix` and
turns individual surfaces off with flags such as `MapAgents`, `MapClientToolProviders`, or
`MapContent`:

```csharp
app.MapHPDAgent("assistant", options =>
{
    options.RoutePrefix = "/api/hpd";
    options.MapClientToolProviders = false;
});
```

## Mapping Surfaces And Authorization

Map each surface onto a separate route group so it can receive independent authorization:

```csharp
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AgentUser", policy => policy.RequireAuthenticatedUser());
    options.AddPolicy("AgentAdmin", policy => policy.RequireRole("AgentAdmin"));
});

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

var hpd = app.MapGroup("/hpd");

hpd.MapHPDAgentRuntimeApi("assistant")
   .RequireAuthorization("AgentUser");

hpd.MapGroup("/client-tools")
   .MapHPDAgentClientToolProvidersApi()
   .RequireAuthorization("AgentUser");

hpd.MapGroup("/admin")
   .MapHPDAgentAdministrationApi("assistant")
   .RequireAuthorization("AgentAdmin");
```

`RequireAuthorization(...)` is standard ASP.NET Core endpoint metadata. You must also register
authentication and authorization services, define the named policies, and add the corresponding
middleware. The HPD library does not choose an authentication scheme.

`MapHPDAgentClientToolProvidersApi()` includes the development attachment route, which does not
require an `IClientToolProviderConnectionAuthorizer`. Production application-gateway deployments
should map `MapAuthorizedHPDClientToolProviderConnection(...)` instead.


## Named Host Profiles

Use named registrations when one ASP.NET Core app needs independent storage, policies, or API
boundaries:

```csharp
builder.Services.AddHPDAgent(
    "support",
    new AgentConfig { SystemInstructions = "You help with support requests." },
    agent => agent.WithOpenAI(model: "gpt-5-mini"));

builder.Services.AddHPDAgent(
    "research",
    new AgentConfig { SystemInstructions = "You help with research tasks." },
    agent => agent.WithOpenAI(model: "gpt-5-mini"));

app.MapGroup("/support-agent").MapHPDAgentRuntimeApi("support");
app.MapGroup("/research-agent").MapHPDAgentRuntimeApi("research");
```

The registration name selects the server-side profile. The URL prefix is whatever you configure.
Each profile's default agent id is its registration name unless the recipe calls
`WithAgentId(...)`. When the definition has no `Name`, its name is the agent id. Additional agent
definitions are created explicitly through that profile's `POST /agents` route.

## Host Profile Contents

Each registration builds one hosted `Agent` from its own recipe. That agent owns:

- the session store
- the agent store
- the content store
- the default agent and any harness subagents declared in code
- the stored definitions in its agent store

Configure stores in the recipe, exactly as a console app does:

```csharp
builder.Services.AddHPDAgent("assistant", definition, agent => agent
    .WithOpenAI(model: "gpt-5-mini")
    .WithFileSessionStore("App_Data/assistant/sessions")
    .WithAgentStore(new JsonAgentStore("App_Data/assistant/agents"), persistOnBuild: false));
```

`WithFileSessionStore(path)` selects a segmented `FileSessionStore` and a file-backed content
store beside it. `WithSessionStore(store)`, `WithAgentStore(store)` or `WithAgentStore(path)`, and
`WithContentStore(store)` supply any implementation. With no store configured, the runtime creates
and owns in-memory session, agent, and content stores.

`GET /storage` reports whether each store was explicitly configured or is the in-memory default,
plus whether the implementation declares `Ephemeral` or `RestartDurable` persistence.
In-memory is a valid implementation, not an error; deployment policy decides whether an ephemeral
store is acceptable.

To use the same store objects across profiles, pass the same instances to each recipe.

### HPD Base-Backed Stores

For restart-durable session journals and stored agent definitions, use
`HPD-Agent.Stores.HpdBase` with HPD Base. The example below selects HPD Base's SQLite
provider and writes its database to `data/hpd-agent.db`:

```csharp
using HPD.Agent.Serialization;
using HPD.Agent.Stores.HpdBase;
using HPD.Base;
using HPD.Base.Sqlite;

if (!AgentEventCompositionHost.TryGetDefaultApplication(out var events))
    throw new InvalidOperationException("A generated application event composition is required.");

builder.Services.AddHPDBase(hpd => hpd
    .AddHpdAgentStores()
    .UseStore(SqliteStore.Configure(options =>
    {
        options.DataSource = "data/hpd-agent.db";
    })));

builder.Services.AddHpdBaseAgentStore();
builder.Services.AddHpdBaseSessionStore(events.Codec);

builder.Services.AddHPDAgent("assistant", definition, agent => agent
    .WithOpenAI(model: "gpt-5-mini")
    .WithSessionStore(agent.ServiceProvider!.GetRequiredService<ISessionStore>())
    .WithAgentStore(agent.ServiceProvider!.GetRequiredService<IAgentStore>(), persistOnBuild: false));
```

Hosting gives the builder the application's service provider before the recipe runs, so the
recipe can resolve stores registered in dependency injection through `agent.ServiceProvider`.

HPD Base is the storage layer; SQLite is the concrete provider selected here. HPD Agent's
adapter translates its session and agent-store contracts into HPD Base collections, while
HPD Base handles persistence through the selected provider. The first startup may create or
update the schema for the registered collections. Keep the database file in persistent
application storage and include it in the application's backup plan.

This SQLite setup stores session metadata, thread records, canonical event blocks and
identities, progressive thread deltas, and stored agent definitions. It does not store
uploaded content or generated artifacts: those use the agent's separate `IContentStore`.

The HPD Base session store must use the same `AgentEventCodec` as the host's event composition.
Use this path when restart durability, centralized storage, or HPD Base-backed backup and
inspection matter; use `WithFileSessionStore(path)` for a simple local filesystem deployment.

SQLite is the provider shown in the current HPD Agent setup. Other HPD Base providers can be
selected through the same `UseStore(...)` boundary as they become available; the HPD Agent
store adapters are designed to sit above that provider choice.

This package covers `ISessionStore` and `IAgentStore`. HPD Base adapters for evaluation
scores/runs (`IScoreStore`) and datasets (`IDatasetStore`) are provided separately by
`HPD-Agent.Evaluations.HpdBase`; see [Datasets and Reports](../evaluations/datasets-and-reports.md#durable-hpd-base-stores).
The packages do not currently provide an HPD Base `IContentStore` adapter. Configure a
file-backed or application-provided content store when uploaded or generated content must
survive restarts.

Created-resource `Location` headers include the mapped route prefix. Content uploads use the
agent's content store, scoped to the thread. Without a configured content store it is in-memory,
so do not treat uploaded content as durable unless a durable content store is configured.

## Agent Lifetime

Each registration hosts one `Agent`. A hosted service builds it when the host starts and disposes
it when the host stops, so middleware start and stop hooks run once per process. Building
validates the default definition against `ValidationLimits` from the transport options.

That one agent serves every session and thread. Different threads run concurrently; one thread
runs one input at a time. A route `agentId` selects the answering agent on the same runtime: the
default agent, a harness subagent declared in code, or a stored definition. An unknown `agentId`
returns `404`. Runtime requests never synthesize or persist a definition.

The recipe is applied once, to the hosted agent, and is not stored in `/agents`. Middleware,
stores, secrets, and provider authentication registered in the recipe belong to the runtime and
reach every agent it runs. Settings that shape a definition, such as `WithOpenAI(...)` or
`WithInstructions(...)`, apply to the default agent; a stored definition carries its own
`clients.chat` and instructions. An updated stored definition takes effect on that agent's next
run.

Code that needs the runtime in-process resolves `HPDAgentHost` from dependency injection. The
first registration is available unkeyed; every registration is also keyed by its name:

```csharp
using HPD.Agent.Hosting.Lifecycle;

app.MapPost("/summarize", async (HPDAgentHost host, string text) =>
{
    var result = await host.Agent.RunAsync(text, agentId: "summarizer");
    return result.Text;
});
```

`host.Agent` is the hosted runtime, `host.Store` its session store, `host.Options` its transport
options, and `host.IsStarted` reports whether the hosted service has built it. Named profiles
resolve with `[FromKeyedServices("research")] HPDAgentHost host`.

Transport behavior is set with `HPDAgentHostTransportOptions`:

```csharp
builder.Services.AddHPDAgent("assistant", definition, recipe, new HPDAgentHostTransportOptions
{
    AllowRecursiveThreadDelete = true,
    ValidationLimits = new AgentConfigValidationLimits { MaximumAgenticIterations = 50 }
});
```

`AllowRecursiveThreadDelete` permits `DELETE …/threads/{id}?recursive=true`. `ValidationLimits`
apply to definitions created or updated over HTTP and to the default definition at startup.

## Runtime Scope

Runtime routes include:

```text
/agents/{agentId}/sessions/{sessionId}/threads/{threadId}/...
```

That scope is used by HTTP input, state, cancellation, resumable SSE, thread executions, and the bidirectional response route. TUI hosted runtimes and bot adapters should map their UI or platform identity into the same runtime scope before sending input or responses.

Each thread has one active execution at a time, owned through the session store's execution
controller. A second work input to a busy thread returns `409 ThreadExecutionActive`.

Hosted clients should load `/state` to restore `activeExecution` and `pendingRequests`, then open `/events?after={generation}:{sequence}`. A client without local projection starts at sequence zero of the observed generation and rebuilds the complete conversation incrementally. See [Hosted Lifecycle And Recovery](hosted-lifecycle-and-recovery.md).

## Related Pages

- [Host Profiles And Agents](../../concepts/host-profiles-and-agents.md)
- [Stored Agent Definitions](stored-agent-definitions.md)
- [Hosted Streaming API](hosted-streaming-api.md)
- [ASP.NET OpenAPI Contracts](openapi-contract.md)
- [Hosted Lifecycle And Recovery](hosted-lifecycle-and-recovery.md)
- [ASP.NET Multi-Agent Workflows](multiagent-aspnet.md)
- [Hosted Endpoints Reference](../../reference/hosted-endpoints.md)
