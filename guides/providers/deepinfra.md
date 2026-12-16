# DeepInfra

The DeepInfra provider uses provider key `deepinfra` and the `HPD-Agent.Providers.DeepInfra` package. `ModelName` is a DeepInfra OpenAI-compatible chat model id.

Set an API key:

```bash
export DEEPINFRA_API_KEY="..."
```

The default endpoint is `https://api.deepinfra.com/v1/openai/`, which sends chat requests to `chat/completions`. Pass `endpoint` to `WithDeepInfra(...)`, set `Endpoint` in `ChatClientConfig`, or use `DEEPINFRA_ENDPOINT` / `DEEPINFRA_BASE_URL` when you need a compatible proxy or custom base URL.

Use fluent chat setup first:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.DeepInfra;

var assistant = new AgentConfig()
    .WithDeepInfra(model: "meta-llama/Meta-Llama-3-8B-Instruct");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Write one sentence about DeepInfra setup.");
Console.WriteLine(result.Text);
```

The equivalent `Clients.Chat` shape is:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "deepinfra"
      },
      "modelName": "meta-llama/Meta-Llama-3-8B-Instruct"
    }
  }
}
```

## Runtime Chat Options

Use `ChatClientConfig` for shared model-call behavior such as temperature, top-p, max output tokens, stop sequences, response format, tools, tool mode, seed, and generic reasoning options. Put agent-level defaults in `AgentConfig.Clients.Chat`; use `AgentRunConfig.Clients.Chat` (`ChatClientConfigOverrides`) to override members for one run.

## Caveats

This provider currently registers the chat family only. DeepInfra also exposes embeddings through its OpenAI-compatible API, but the HPD provider defers embeddings until the shared provider abstractions have a clean embedding base.

DeepInfra chat uses HPD's shared OpenAI-compatible chat-completions client. It supports token streaming, function tools, response format and tool mode, seed, max output tokens, top-p, temperature, and stop sequences where the selected DeepInfra model supports them.

Runtime validation checks model and endpoint configuration. Runtime chat options are applied through `Clients.Chat` and `AgentRunConfig.Clients.Chat`. Credentials are resolved lazily when a run first acquires this provider client; a missing credential fails that run, not `BuildAsync()`.

## Related Reading

- [Provider Setup Overview](overview.md)
- [Provider Families](../../reference/provider-families.md)
- [Provider Keys And Environment Variables](../../reference/provider-keys-and-env-vars.md)
