# The model transport is explicit

This pre-1.0 change removes `AgentModelTransportMode.Auto`. It is breaking; there are no aliases.

A run uses the first transport that is set: the run's `Clients.Transport`, the agent's, the runtime default, then `Chat`. A configured realtime client never selects `Realtime` by itself.

```csharp
var assistant = new AgentConfig()
    .WithOpenAIRealtime("gpt-realtime")
    .WithTransport(AgentModelTransportMode.Realtime);

await using var runtime = await new AgentRuntimeBuilder()
    .WithDefaultTransport(AgentModelTransportMode.Chat)
    .AddAgent("assistant", assistant)
    .BuildAsync();
```

Before, an agent's own `Clients.Transport` did not reach its runs. Now it does.

A subagent no longer inherits the transport of the agent that calls it. It uses its own run setting, its own definition, the runtime default, then `Chat`.

When the transport's client is missing, the run fails with a client setup diagnostic:

| Code | When |
| --- | --- |
| `transport.chat_client_required` | The transport is `Chat`, no chat client is configured, and a realtime client is. The guidance says how to set the transport to `Realtime`. |
| `transport.realtime_client_required` | The transport is `Realtime` and no realtime client is configured. Before, this was an `InvalidOperationException`. |

## Removed and changed

| Before | After |
| --- | --- |
| `AgentModelTransportMode.Auto = 0`, `Chat = 1`, `Realtime = 2` | `Chat = 0`, `Realtime = 1` |
| `AgentClientsConfig.Transport` was `AgentModelTransportMode`, default `Auto` | `AgentModelTransportMode?`, default `null` (not set) |
| `clients.transport` in JSON was a number | A name: `"chat"` or `"realtime"`. `"auto"`, numbers, and other names are refused |
| — | `AgentConfig.WithTransport(AgentModelTransportMode)` |
| — | `AgentRuntimeBuilder.WithDefaultTransport(AgentModelTransportMode)` |
| A subagent used its parent's run or agent transport when it set none | It never inherits the parent's transport |
| TypeScript `transport?: number \| null` | `transport?: "chat" \| "realtime" \| null` |
