# Hosted runtime

In this setup the agent runs on a server and the terminal app talks to it over HTTP. The app code does not change: `AgentThread`, `MapTranscript`, `ShowRequestsWith` and `thread.Actions` take the same `HPDAgentHostingServices` as in [Local runtime](./local-runtime.md). Only the way you get the services changes.

You need two packages on the client: `HPD-Agent.TUI` and `HPD-Agent.Hosting.Remote`. The server uses `HPD-Agent.AspNetCore`.

## Map the server

```csharp
var builder = WebApplication.CreateSlimBuilder();
builder.Services.AddHPDAgentRuntime(runtime =>
{
    runtime.AddSecretResolver(new ConfigurationSecretResolver(configuration));
    runtime.WithInMemorySessionStore();
    runtime.WithPermissions();
    runtime.AddAgent("assistant", config, isDefault: true);
});

await using var app = builder.Build();
app.MapHPDAgent();
await app.RunAsync();
```

`MapHPDAgent` maps sessions, threads, streaming, content, agents and `/composition/*`. It returns the route group, so you can require authorization on it.

Provider account routes (sign-in methods, accounts, browser and device sign-in, sign-out, connection test, under `/composition/providers`) are not mapped by default, because they sign accounts out and spend provider quota. Turn them on with `MapProviderAccounts` and authorize the group first.

```csharp
app.MapHPDAgent(options =>
{
    options.RoutePrefix = "/api";
    options.MapProviderAccounts = true;
});
```

## Connect the client

```csharp
var services = await HPDAgentHostingServices.ConnectAsync(
    new Uri("https://agents.example.com/api"),
    new RemoteHostingOptions
    {
        Headers = { ["Authorization"] = $"Bearer {token}" },
        ProviderComposition = GeneratedProviderComposition.Composition
    });
```

`ConnectAsync` comes from `HPD.Agent.Hosting.Remote`. The result has all ten services, and a failed call returns the same status, error code and messages as the in-process service. A transport failure throws instead of becoming a result.

`RemoteHostingOptions`:

| Option | Meaning |
| --- | --- |
| `Headers` | Sent with every request, such as `Authorization`. |
| `HttpClient` | Your own client. Requests go through it, so its handler and lifetime stay yours; the services never dispose it. |
| `HttpMessageHandler` | The handler of the client the services create. Ignored when `HttpClient` is set. |
| `Timeout`, `Retry` | How long a request may take to return headers, and the retry policy for requests that are safe to repeat. |
| `ProviderComposition` | How run configurations are encoded for `/inputs`. When null, the app's generated composition is used. |
| `EventComposition`, `InputComposition` | The event and input catalogs the server must match. When null, the app's generated ones are used. |
| `RequireMatchingComposition` | Default `true`. See below. |

The bundle has no lifetime of its own. If you pass an `HttpClient`, dispose it when the app exits.

## The base address is the API root

The `Uri` you pass is the API root including the route prefix the server mapped. If the server calls `MapHPDAgent` with `RoutePrefix = "/api"`, or inside a group, connect to `https://host/api`, not `https://host`. A client address that leaves the prefix out asks for routes the server does not have at that path. The base address of a caller-owned `HttpClient` is not used for this; the `Uri` argument is.

## Composition must match

`ConnectAsync` reads `/composition/events` and `/composition/inputs` and compares their digests with the client's own. If they differ it throws `RemoteCompositionMismatchException` while connecting, naming the catalog (`events` or `inputs`). Build the client against the same modules as the server, or pass the matching composition in the options. A server that does not map `/composition/*` fails to connect.

Both sides need a composition: the server to decode what the client sends, the client to encode run configurations and decode events. `RequireMatchingComposition = false` tolerates a mismatch; use it only to inspect an incompatible server.

## What runs over which route

| Thing | Route |
| --- | --- |
| Sessions, threads, executions, agents, content | The matching REST routes |
| Messages, cancel, compaction | `POST .../inputs` |
| Permission, question and client-tool answers | `POST .../responses` |
| Thread events | `GET .../events` as server-sent events |
| Providers, harnesses, event and input catalogs | `/composition/*` |

Reserved runtime inputs are refused on the client, as `InternalInput`.

A run configuration you set through `thread.Actions.RunConfig` or pass to `SubmitAsync` must be something the server can receive. Settings that only make sense in your process (callbacks, runtime middleware, client app providers and similar) cannot be sent, and the submit comes back as a failed result with an error code.

## Recovery

`AgentThread` follows the thread with server-sent events. Each committed event carries a cursor. When the connection drops, or the server reports that the client fell behind, the thread reconnects and reads again after the last event it applied. A message still open is read again from its start, and nothing is applied twice. Streamed text chunks that were not yet committed are not replayed; the committed final message replaces partial text.

`thread.FeedChanged` tells your app which state it is in: `Live`, `Reconnecting` (retried with backoff; the failure is reported through `Faulted`) or `Stopped` (the thread no longer exists). The sample shows `reconnecting…` or `the thread no longer exists` on its status line. For the server's side of these guarantees, see [Hosted lifecycle and recovery](../hosting/hosted-lifecycle-and-recovery.md).

## The sample

```bash
# Host the demo agent and an OpenRouter agent named "assistant".
dotnet run --project samples/HPD-Agent.TUI.Sample -f net10.0 -- serve --urls http://localhost:5100

# In another terminal.
dotnet run --project samples/HPD-Agent.TUI.Sample -f net10.0 -- connect http://localhost:5100
```

`connect` takes `--agent`, `--session`, `--thread` and `--header Name=Value` (repeatable). It exits with a message when the server cannot be reached, has no such agent, or its compositions differ. `Shell/ChatBackend.cs` is the one place that chooses between `HPDAgentHostingServices.Create` and `ConnectAsync`.

## Known limits

- Not-found over HTTP carries an error code and message only where the service attached one. A bare not-found has neither, so the client can tell less about it than in-process code can.
- `GetSecretSourceAsync` is server-only. The remote service throws `NotSupportedException` whose message starts with `Unsupported`. A client cannot see whether the server has a provider's secrets.
- The sample's `/model` in `connect` lists the server's providers, but the server reports no models per provider, so the picker asks you to type a model id. Every server provider shows as ready, and `/providers` is not offered because it configures local secrets.
- Between `ObserveThreadEventsAsync` and the first read, uncommitted streamed chunks can be missed. Committed events are always recovered from the cursor.
- A server that keeps sessions in memory, like the sample's `serve`, loses them when it restarts. A client open on a lost thread then reports that the thread no longer exists and does not recover; open another thread. Use a persistent session store on the server if clients must survive a restart.
- Provider account calls need the routes, so they fail when the server did not enable `MapProviderAccounts`.

## Related

- [Terminal UI overview](./overview.md)
- [Local runtime](./local-runtime.md)
- [Hosted lifecycle and recovery](../hosting/hosted-lifecycle-and-recovery.md)
