# ASP.NET Core Hosting

HPD Agent hosting exposes sessions, threads, stored agent definitions, authoritative runtime state, input submission, resumable committed events, content, and middleware response endpoints through ASP.NET Core minimal APIs.

The core hosting model is:

```text
AddHPDAgent(...) registers a host profile: one AgentRuntime, its default agent, and a runtime recipe
MapHPDAgent(...) maps the complete HTTP surface for that runtime
MapHPDAgentRuntimeApi(...) maps the application runtime surface
MapHPDAgentClientToolProvidersApi(...) maps client-tool attachment routes
MapHPDAgentAdministrationApi(...) maps stored definitions and administration
agentId + sessionId + threadId selects the agent and thread an input runs on
```

`AddHPDAgent(definition, configure)` takes two things. `definition` is an `AgentConfig`: the
runtime's default agent, registered under the profile name. `configure` is an
`Action<AgentRuntimeBuilder>`: the same runtime recipe a console app writes for stores, secrets,
permissions, sandbox, shared middleware, and more agents with `AddAgent(...)`. Hosting applies the
recipe once and calls `BuildAsync()` to build one `AgentRuntime`, which serves every session and
thread of that registration. Agent settings such as the provider, instructions, and harnesses
belong on the `AgentConfig`. Stored agents are created through the administration API.

Use [Host Profiles And Agents](../../concepts/host-profiles-and-agents.md) for the lifecycle
difference between the runtime, an agent definition, a session, and a thread, and
[The Runtime And Its Agents](../../concepts/runtime-and-agents.md) for code and stored agents.

## Minimal Setup

```csharp
using HPD.Agent;
using HPD.Agent.AspNetCore;
using HPD.Agent.Providers.OpenAI;

var builder = WebApplication.CreateBuilder(args);

var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithInstructions("You are a concise helpful assistant.");

builder.Services.AddHPDAgent("assistant", assistant);

var app = builder.Build();

app.MapGroup("/hpd").MapHPDAgentRuntimeApi("assistant");

app.Run();
```

When the host starts, hosting builds the `assistant` profile's runtime with the definition
registered as its default agent under the id `assistant`. `MapHPDAgentRuntimeApi` maps the
application-facing session, thread, execution, capability, composition, content, streaming,
runtime-state, and middleware-response routes.

The default agent can also come from a file or from configuration:

```csharp
// JSON or YAML, read at startup.
builder.Services.AddHPDAgentFromFile("assistant", "agents/assistant.yaml",
    runtime => runtime.WithFileSessionStore("App_Data/assistant/sessions"));

// Bound from an IConfiguration section.
builder.Services.AddHPDAgentFromConfiguration("assistant",
    builder.Configuration.GetSection("Agent"));
```

The file or section holds the whole definition, including its `clients.Chat` provider and model.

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
builder.Services.AddHPDAgent("support", new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithInstructions("You help with support requests."));

builder.Services.AddHPDAgent("research", new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithInstructions("You help with research tasks."));

app.MapGroup("/support-agent").MapHPDAgentRuntimeApi("support");
app.MapGroup("/research-agent").MapHPDAgentRuntimeApi("research");
```

The registration name selects the server-side profile. The URL prefix is whatever you configure.
Each profile's default agent id is its registration name. When the definition has no `Name`, its
name is the agent id. The recipe can register more code agents with
`AddAgent(id, config)`; stored agents are created through that profile's `POST /agents` route.

## Host Profile Contents

Each registration builds one `AgentRuntime` from its own recipe. That runtime owns:

- the session store
- the agent store
- the content store
- its code agents: the default agent, agents the recipe adds with `AddAgent(...)`, and harness
  subagents declared in code
- the stored agents in its agent store

Configure stores in the recipe, exactly as a console app does:

```csharp
builder.Services.AddHPDAgent("assistant", definition, runtime => runtime
    .WithFileSessionStore("App_Data/assistant/sessions")
    .WithAgentStore(new JsonAgentStore("App_Data/assistant/agents")));
```

`WithFileSessionStore(path)` selects a segmented `FileSessionStore` and a file-backed content
store beside it. `WithSessionStore(store)`, `WithAgentStore(store)` or `WithAgentStore(path)`, and
`WithContentStore(store)` supply any implementation. With no store configured, the runtime creates
and owns in-memory session, agent, and content stores. Code agents are never written to the agent
store; it holds only stored agents.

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

WebApplication? app = null;
builder.Services.AddHPDAgent("assistant", definition, runtime => runtime
    .WithSessionStore(app!.Services.GetRequiredService<ISessionStore>())
    .WithAgentStore(app.Services.GetRequiredService<IAgentStore>()));

app = builder.Build();
```

The recipe runs when the host starts, after the application is built, so it resolves the stores
registered in dependency injection from the application's services.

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

## Runtime Lifetime

Each registration hosts one `AgentRuntime`. A hosted service builds it when the host starts and
disposes it when the host stops, so shared middleware start and stop hooks run once per process.
Building validates every code agent's definition against the runtime's validation limits (set with
`WithDefinitionValidationLimits(...)`) and against the runtime's composition: a provider, harness,
harness function, or middleware the composition does not have fails the host's start with a
`ValidationException` whose errors start with `agent_provider_unknown`,
`agent_provider_family_unsupported`, `agent_harness_unknown`, `agent_harness_function_unknown`, or
`agent_middleware_unknown`. Building builds no agent; each agent is built the first time it runs or
is inspected, then cached.

That one runtime serves every session and thread. Different threads run concurrently; one thread
runs one input at a time. An input's `agentId` selects the answering agent on the same runtime: the
default agent, another code agent, a harness subagent declared in code, or a stored agent. An
unknown `agentId` returns `404`. Runtime requests never synthesize or persist a definition.

The recipe is applied once, to the runtime, and is not stored in `/agents`. Shared middleware,
stores, secrets, and provider authentication registered in the recipe belong to the runtime and
reach every agent it runs. Settings that shape an agent, such as `WithOpenAI(...)` or
`WithInstructions(...)`, are `AgentConfig` methods and belong to the definition they are called on;
a stored agent carries its own `clients.Chat` and instructions. An updated stored agent takes effect
on its next run.

Code that needs the runtime in-process resolves `HPDAgentHost` from dependency injection. The
first registration is available unkeyed; every registration is also keyed by its name:

```csharp
using HPD.Agent.Hosting.Lifecycle;

app.MapPost("/summarize", async (HPDAgentHost host, string text) =>
{
    var result = await host.Runtime.RunAsync(text, agentId: "summarizer");
    return result.Text;
});
```

`host.Runtime` is the profile's `AgentRuntime`, `host.Store` its session store, `host.Options` its
transport options, and `host.IsStarted` reports whether the hosted service has built the runtime.
Reading `host.Runtime` before the host starts throws `InvalidOperationException`. Named profiles
resolve with `[FromKeyedServices("research")] HPDAgentHost host`.

Adapters that host a runtime without `AddHPDAgent(...)`, such as bots and the TUI, construct the
handle directly. `new HPDAgentHost(runtime)` hosts a runtime that is already built;
`new HPDAgentHost(name, build)` takes a `Func<CancellationToken, Task<AgentRuntime>>` and builds the
runtime when `StartAsync()` is called. Either way the host disposes the runtime when it is disposed:

```csharp
await using var host = new HPDAgentHost("assistant", ct => new AgentRuntimeBuilder()
    .WithFileSessionStore("App_Data/assistant/sessions")
    .AddAgent("assistant", assistant)
    .BuildAsync(ct));

await host.StartAsync();
```

Transport behavior is set with `HPDAgentHostTransportOptions`:

```csharp
builder.Services.AddHPDAgent("assistant", definition, transport: new HPDAgentHostTransportOptions
{
    AllowRecursiveThreadDelete = true
});
```

`AllowRecursiveThreadDelete` permits `DELETE …/threads/{id}?recursive=true`. Without it, a
recursive delete of a thread that has children returns `400 RecursiveDeleteDisabled`, and a
childless thread is still deleted.

## Runtime Scope

Runtime routes name the thread:

```text
/sessions/{sessionId}/threads/{threadId}/...
```

That scope is used by HTTP input, state, cancellation, resumable SSE, thread executions, and the bidirectional response route. Input names the agent that runs it in its body. TUI hosted runtimes and bot adapters should map their UI or platform identity into the same runtime scope before sending input or responses.

Each thread has one active execution at a time, owned through the session store's execution
controller. A user message sent to a busy thread joins the running turn or starts the next one;
other work on a busy thread returns `409 ThreadExecutionActive`.

Hosted clients should load `/state` to restore `activeExecution` and `pendingRequests`, then open `/events?after={sequence}`. A client without local projection starts at sequence zero and rebuilds the complete conversation incrementally. See [Hosted Lifecycle And Recovery](hosted-lifecycle-and-recovery.md).

## Related Pages

- [Host Profiles And Agents](../../concepts/host-profiles-and-agents.md)
- [Stored Agent Definitions](stored-agent-definitions.md)
- [Hosted Streaming API](hosted-streaming-api.md)
- [ASP.NET OpenAPI Contracts](openapi-contract.md)
- [Hosted Lifecycle And Recovery](hosted-lifecycle-and-recovery.md)
- [ASP.NET Multi-Agent Workflows](multiagent-aspnet.md)
- [Hosted Endpoints Reference](../../reference/hosted-endpoints.md)
- [Agent Studio](agent-studio.md)
