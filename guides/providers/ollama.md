# Ollama

The Ollama provider uses provider key `ollama` and the `HPD-Agent.Providers.Ollama` package. It does not require an API key. `ModelName` is a local Ollama model tag, such as `llama3.2` or `llama3:8b`.

Start Ollama and make sure the model is available locally:

```bash
ollama pull llama3.2
```

Use fluent setup:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Ollama;

var assistant = new AgentConfig()
    .WithOllama(model: "llama3.2");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Write one sentence about local model setup.");
Console.WriteLine(result.Text);
```

Provider configuration stay small. Configure the Ollama server connection on the provider, and put model behavior on the agent's `Clients.Chat` default or a run's `Clients.Chat` overrides:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Ollama;

var assistant = new AgentConfig()
    .WithOllama(
        model: "qwen3:latest",
        endpoint: "http://localhost:11434",
        configure: ollama =>
        {
            ollama.TimeoutMs = 120_000;
        })
    .WithOllamaChatRequestOptions(ollama =>
    {
        ollama.KeepAlive = "10m";
        ollama.NumCtx = 8192;
        ollama.NumGpu = 99;
        ollama.UseMlock = true;
    });
```

The provider helper writes the same portable fields, typed `providerConfig`, and typed `providerOptions` into `Clients.Chat`. Use the [runtime selection guide](runtime-selection-and-authentication.md) for the canonical JSON and YAML shape.

Endpoint resolution in fluent setup checks:

1. the explicit `endpoint` argument
2. `OLLAMA_ENDPOINT`
3. `OLLAMA_HOST`
4. `http://localhost:11434`

## Runtime Options

Use `Clients.Chat` or `AgentRunConfig.Clients.Chat` for generic model behavior:

- `ModelId`
- `Temperature`
- `TopP`
- `TopK`
- `MaxOutputTokens`
- `FrequencyPenalty`
- `PresencePenalty`
- `Seed`
- `StopSequences`
- `ResponseFormat`
- `Reasoning`

Use `OllamaChatRequestOptions` for Ollama-only request properties:

| Option | Ollama key | Meaning |
| --- | --- | --- |
| `KeepAlive` | `keep_alive` | How long Ollama keeps the model loaded after the request, such as `10m`, `1h`, or `-1`. |
| `Template` | `template` | Prompt template override for this request. This overrides the template defined in the model file. |
| `NumCtx` | `num_ctx` | Context window size used by the model. |
| `NumGqa` | `num_gqa` | Grouped-query-attention group count required by some model architectures. |
| `NumGpu` | `num_gpu` | Number of layers to offload to GPU. |
| `MainGpu` | `main_gpu` | Main GPU index for small tensors when multiple GPUs are available. |
| `NumBatch` | `num_batch` | Maximum batch size for prompt processing. |
| `NumThread` | `num_thread` | Number of CPU threads used for generation. Ollama auto-detects when unset. |
| `NumKeep` | `num_keep` | Number of tokens to keep from the initial prompt. Ollama supports `-1` to keep all. |
| `MiroStat` | `mirostat` | Enables Mirostat sampling: `0` disabled, `1` Mirostat, `2` Mirostat 2.0. |
| `MiroStatEta` | `mirostat_eta` | Mirostat learning rate. Higher values react more quickly to feedback. |
| `MiroStatTau` | `mirostat_tau` | Mirostat target entropy. Lower values are more focused; higher values add variety. |
| `RepeatLastN` | `repeat_last_n` | Number of prior tokens considered for repetition penalties. Ollama supports `0` to disable and `-1` for the full context. |
| `RepeatPenalty` | `repeat_penalty` | Repetition penalty strength. Higher values penalize repetition more strongly. |
| `MinP` | `min_p` | Minimum probability threshold relative to the most likely token. |
| `TypicalP` | `typical_p` | Locally typical sampling value. Lower values make output more conservative. |
| `TfsZ` | `tfs_z` | Tail-free sampling value. A value near `1` disables the setting. |
| `PenalizeNewline` | `penalize_newline` | Whether newline tokens are penalized during repetition control. |
| `UseMmap` | `use_mmap` | Whether model weights are memory-mapped. |
| `UseMlock` | `use_mlock` | Whether to lock model memory to avoid swapping. |
| `LowVram` | `low_vram` | Enables low-VRAM mode. |
| `F16kv` | `f16_kv` | Enables f16 key/value cache. |
| `LogitsAll` | `logits_all` | Returns logits for all tokens, not only the last token. |
| `VocabOnly` | `vocab_only` | Loads only the vocabulary, not model weights. |
| `Numa` | `numa` | Enables NUMA support. |

Sampling values that already exist on `ChatClientConfig`, such as `Temperature`, `TopP`, `TopK`, `MaxOutputTokens`, `Seed`, `FrequencyPenalty`, `PresencePenalty`, and `StopSequences`, stay on `Clients.Chat` or `AgentRunConfig.Clients.Chat`.

## Decisions

The `ollama` provider also gives an agent a decision client (`Clients.Decision`) for the decision models an Ollama server serves. It sends each call over the System One protocol to `{endpoint}/v1/systemone`, with no API key:

```csharp
var assistant = new AgentConfig().WithOllama("llama3");
assistant = assistant.WithClientConfig(ProviderClientFamily.Decision, new DecisionClientConfig
{
    Provider = assistant.Clients!.Chat!.Provider,
    ModelName = "clm-latest"
});
```

`ModelName` is required. Requests and answers map to Microsoft.Extensions.AI as described for [TypeSafe (Jev)](typesafe.md#how-requests-are-sent): every question needs instructions. Image `DataContent`, and WAV audio for audio models, is sent in the request's `images` field and shared by every question; a vision or audio model is needed. At most 64 questions are sent, 255 choice candidates and 10 score levels, checked before the request is sent; the model's context and Ollama's request size limits are checked by the server. To set `keep_alive` for a decision call, return `new JsonObject { ["keep_alive"] = "10m" }` from `DecisionOptions.RawRepresentationFactory`.

## Caveats

Validation checks endpoint URI shape. A successful build still requires a reachable Ollama server and a pulled model.

`OLLAMA_ENDPOINT` and `OLLAMA_HOST` are used by fluent `.WithOllama(...)`. JSON/config setup should include `Endpoint` when the server is not at `http://localhost:11434`.
