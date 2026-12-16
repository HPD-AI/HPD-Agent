# Provider Setup Overview

Provider setup has one shape:

1. Install the provider package.
2. Let the source generator include its provider manifest in the application.
3. For DI hosts, call `AddHpdGeneratedProviders()`.
4. Configure an optional default on the agent's `AgentConfig` or provide `Clients.*` per run.
5. Put secrets in environment variables or an explicit secret resolver.
6. Register the agent on an `AgentRuntimeBuilder` and run it with `runtime.RunAsync(...)`.

## Provider Capability Snapshot

Provider keys do not all mean the same thing. Some keys only create chat clients; some keys create multiple client families; some features such as hosted files or native realtime require a specific family slot.

| Provider key | Chat | STT | TTS | Realtime | Images | Embeddings | Hosted files | Notes |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `openai` | yes | yes | yes | yes | yes | yes | yes | Chat and non-audio families come from `HPD-Agent.Providers.OpenAI`; audio families come from the OpenAI audio provider package. |
| `azure-openai` | yes | no | no | no | yes | yes | yes | Traditional Azure OpenAI resource path; `ModelName` is a deployment name. |
| `azure-ai` | yes | no | no | no | no | no | no | Azure AI Projects / Foundry chat path; endpoint/auth requirements differ from `azure-openai`. |
| `anthropic` | yes | no | no | no | no | no | no | Chat provider package. |
| `cohere` | yes | no | no | no | no | yes | no | Net10-only chat and embeddings provider package. Streaming produces a single final update. |
| `dashscope` | yes | no | no | no | no | yes | no | Net10-only chat and embeddings provider package backed by the Cnblogs DashScope MEAI adapter. |
| `cerebras` | yes | no | no | no | no | no | no | Chat provider package backed by Cerebras' OpenAI-compatible chat completions API. |
| `deepseek` | yes | no | no | no | no | no | no | Chat provider package backed by DeepSeek's OpenAI-compatible chat completions API. |
| `deepinfra` | yes | no | no | no | no | no | no | Chat provider package backed by the shared OpenAI-compatible chat-completions client. |
| `fireworks` | yes | no | no | no | no | no | no | Net10-only chat provider package backed by the shared OpenAI-compatible chat-completions base. |
| `sambanova` | yes | no | no | no | no | no | no | Chat provider package backed by SambaNova's OpenAI-compatible chat completions API. |
| `hyperbolic` | yes | no | no | no | no | no | no | Chat provider package backed by Hyperbolic's OpenAI-compatible chat completions API. |
| `ovhcloud` | yes | no | no | no | no | no | no | Chat provider package backed by OVHcloud AI Endpoints' OpenAI-compatible chat completions API. |
| `nscale` | yes | no | no | no | no | no | no | Chat provider package backed by Nscale's OpenAI-compatible chat completions API. |
| `venice` | yes | no | no | no | no | no | no | Chat provider package backed by Venice.ai's OpenAI-compatible chat completions API. |
| `perplexity` | yes | no | no | no | no | no | no | Chat provider package backed by Perplexity's OpenAI-compatible Sonar API. |
| `lmstudio` | yes | no | no | no | no | no | no | Local chat provider package backed by LM Studio's OpenAI-compatible local server. |
| `nebius` | yes | no | no | no | no | no | no | Chat provider package backed by Nebius Token Factory's OpenAI-compatible API. |
| `nvidia-nim` | yes | no | no | no | no | no | no | Chat provider package backed by NVIDIA NIM's OpenAI-compatible API. |
| `siliconflow` | yes | no | no | no | no | no | no | Chat provider package backed by SiliconFlow's OpenAI-compatible API. |
| `scaleway` | yes | no | no | no | no | no | no | Chat provider package backed by Scaleway Generative APIs' OpenAI-compatible API. |
| `zai` | yes | no | no | no | no | no | no | Chat provider package backed by Z.AI's OpenAI-compatible API. |
| `minimax` | yes | no | no | no | no | no | no | Chat provider package backed by MiniMax's OpenAI-compatible API. |
| `together` | yes | no | no | no | no | yes | no | Net10-only chat and embeddings provider package. Supports token streaming, function tools, reasoning content, and JSON object responses. |
| `xai` | yes | no | no | no | no | no | no | Chat provider package backed by the shared OpenAI-compatible chat-completions client. Images, embeddings, audio, files, batches, and deferred completions are deferred. |
| `groq` | yes | no | no | no | no | no | no | Net10-only chat provider package backed by Groq's OpenAI-compatible chat completions API. |
| `moonshot` | yes | no | no | no | no | no | no | Net10-only chat provider package backed by Moonshot/Kimi's OpenAI-compatible chat completions API. |
| `replicate` | no | no | no | no | yes | no | no | Net10-only image generation provider package backed by bounded Replicate model predictions. |
| `google-ai` | yes | no | no | no | no | no | no | Chat provider package. |
| `ollama` | yes | no | no | no | no | no | no | Local or server-backed chat; no API key required. |
| `huggingface` | yes | no | no | no | no | no | no | Chat provider package. |
| `mistral` | yes | no | no | no | no | no | no | Chat provider package. |
| `bedrock` | yes | no | no | no | no | no | no | Uses AWS SDK credential behavior. |
| `onnx-runtime` | yes | no | no | no | no | no | no | Local ONNX Runtime GenAI chat provider. |
| `elevenlabs` | no | yes | yes | no | no | no | no | Realtime Scribe is exposed through the speech-to-text family, not `Clients.Realtime`. |

Use this table to choose the provider family slot. Then open the provider-specific page for package names, environment variables, and typed options.

Fluent setup should be the first choice in application code:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Anthropic;

var assistant = new AgentConfig()
    .WithAnthropic(model: "claude-3-5-sonnet-latest");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Summarize provider setup in one sentence.");
Console.WriteLine(result.Text);
```

JSON or configuration setup is useful when agent definitions are stored outside code. Use `Clients.Chat`:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "anthropic"
      },
      "modelName": "claude-3-5-sonnet-latest"
    }
  }
}
```

Provider-specific construction and transport options live on the same family config through `ProviderConfig`. For example, audio providers use provider configuration for voice, output format, speech speed, transcript options, and realtime provider ids. Chat providers use provider configuration only for controls that are native to that provider or SDK.

Provider and model selection uses `AgentRunConfig.Clients.Chat.Provider.Key` and `ModelName`. Runtime chat behavior uses `ChatClientConfig`: temperature, top-p, max output tokens, stop sequences, response format, tools, tool mode, seed, and generic reasoning options. Agent-level defaults belong in `AgentConfig.Clients.Chat`; per-run overrides belong in `AgentRunConfig.Clients.Chat` (`ChatClientConfigOverrides`).

In C# code, use the provider's typed config with `SetProviderConfig(...)` when available. In stored JSON, use the `ProviderConfig` object.

## Fluent Helpers And Family Config

Most application code should use the provider methods on `AgentConfig` because they keep setup short and strongly typed:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.Audio.OpenAI;

var assistant = new AgentConfig()
    .WithOpenAITextToSpeech(model: "tts-1", voice: "nova");
```

Those helpers do not create a different system. They populate the same `Clients.*` family config that JSON uses:

| Setup style | Best for | Tradeoff |
| --- | --- | --- |
| `AgentConfig` provider method | Normal C# apps, samples, tests, local setup. | Requires referencing the provider package in code. |
| `Clients.*` JSON/config | Stored agent definitions, FFI, generated configs, control planes. | More verbose; provider configurations are stored in `ProviderConfig`. |
| Manual `ChatClientConfig` + `SetProviderConfig(...)` | Advanced C# composition or dynamic family wiring. | More ceremony, but exact control over the family slot. |

For audio, provider setup and behavior are separate. `.WithOpenAITextToSpeech(...)` chooses a TTS provider; `WithVoice(...)` (`VoiceConfig`) decides how the agent behaves on calls, when replies are read aloud, and what happens to uploaded audio files. See [Audio Overview](../audio/overview.md).

## Provider Keys

Use these current chat provider keys:

| Provider | Key | Primary setup page |
| --- | --- | --- |
| OpenAI | `openai` | [OpenAI And Azure OpenAI](openai-and-azure-openai.md) |
| Azure OpenAI | `azure-openai` | [OpenAI And Azure OpenAI](openai-and-azure-openai.md) |
| Azure AI | `azure-ai` | [Azure AI](azure-ai.md) |
| Anthropic | `anthropic` | [Anthropic](anthropic.md) |
| Cohere | `cohere` | [Cohere](cohere.md) |
| DashScope | `dashscope` | [DashScope](dashscope.md) |
| Cerebras | `cerebras` | [Cerebras](cerebras.md) |
| DeepSeek | `deepseek` | [DeepSeek](deepseek.md) |
| DeepInfra | `deepinfra` | [DeepInfra](deepinfra.md) |
| Fireworks AI | `fireworks` | [Fireworks AI](fireworks.md) |
| SambaNova | `sambanova` | [SambaNova](sambanova.md) |
| Hyperbolic | `hyperbolic` | [Hyperbolic](hyperbolic.md) |
| OVHcloud AI Endpoints | `ovhcloud` | [OVHcloud AI Endpoints](ovhcloud.md) |
| Nscale | `nscale` | [Nscale](nscale.md) |
| Venice.ai | `venice` | [Venice.ai](venice.md) |
| Perplexity | `perplexity` | [Perplexity](perplexity.md) |
| LM Studio | `lmstudio` | [LM Studio](lmstudio.md) |
| Nebius Token Factory | `nebius` | [Nebius Token Factory](nebius.md) |
| NVIDIA NIM | `nvidia-nim` | [NVIDIA NIM](nvidia-nim.md) |
| SiliconFlow | `siliconflow` | [SiliconFlow](siliconflow.md) |
| Scaleway Generative APIs | `scaleway` | [Scaleway Generative APIs](scaleway.md) |
| Z.AI | `zai` | [Z.AI](zai.md) |
| MiniMax | `minimax` | [MiniMax](minimax.md) |
| Together AI | `together` | [Together AI](together.md) |
| xAI | `xai` | [xAI](xai.md) |
| Groq | `groq` | [Groq](groq.md) |
| Moonshot | `moonshot` | [Moonshot](moonshot.md) |
| Replicate | `replicate` | [Replicate](replicate.md) |
| Google AI | `google-ai` | [Google AI](google-ai.md) |
| Ollama | `ollama` | [Ollama](ollama.md) |
| TypeSafe (Jev) | `typesafe` | [TypeSafe (Jev)](typesafe.md) |
| Hugging Face | `huggingface` | [Hugging Face](huggingface.md) |
| Mistral | `mistral` | [Mistral](mistral.md) |
| Amazon Bedrock | `bedrock` | [Amazon Bedrock](bedrock.md) |
| ONNX Runtime | `onnx-runtime` | [ONNX Runtime](onnx-runtime.md) |
| OpenAI audio | `openai` | [OpenAI Audio](openai-audio.md) |
| ElevenLabs audio | `elevenlabs` | [ElevenLabs Audio](elevenlabs-audio.md) |

OpenRouter and Azure AI Inference legacy are outside the primary setup path. OpenRouter has a provider package with an `AgentConfig.WithOpenRouter(...)` method, which also provides a decision client (`Clients.Decision`), but no setup page. Azure AI Inference is obsolete and should be treated as legacy-only.

## Agent Definition Style

HPD separates provider selection from agent definition.

Use an `AgentConfig` registered with `AgentRuntimeBuilder.AddAgent(...)` when the app owns the agent definition in code. Use stored agent definitions when a hosted app needs to create, update, list, or select agent configs at runtime. Both are the same `AgentConfig`, and both are checked against the runtime's provider composition: a definition whose `clients.{Family}.provider.key` names a provider the application does not reference is refused with `agent_provider_unknown`, and a provider that does not implement the family with `agent_provider_family_unsupported` (for example `clients.Chat.provider.key`). A code agent is checked at `BuildAsync()`; a stored agent when it is created or updated. `runtime.Composition.Providers` lists the providers the runtime can use, with their families and secret names; hosted apps read the same list from `GET /composition/providers`. Model lists are empty unless the runtime is built with a model catalog: `AgentRuntimeBuilder.WithProviderModelCatalog(...)`, or `WithModelsDev(catalog)` from `HPD-Agent.ModelsDev`. The catalog is read once, at `BuildAsync()`; a failing catalog leaves the lists empty instead of failing the build.

When construction depends on application services or policy that should not be stored as JSON, put it in the hosted runtime's recipe: `AddHPDAgentRuntime(name, runtime => ...)` applies the same `AgentRuntimeBuilder` chain a console app uses, and services come from the runtime's service provider. Live parts such as an existing `IChatClient` (`WithChatClient(...)`) or a client wrapper are process-local parts of the `AgentConfig`; a definition that carries them is a code agent and cannot be stored. See [The Runtime And Its Agents](../../concepts/runtime-and-agents.md).

This is different from frameworks where each provider produces a different agent subclass. In HPD, provider packages create family-specific clients; the `AgentRuntime` still owns sessions, threads, middleware, events, tools, and hosting behavior.

## Setup Caveats

`BuildAsync()` validates each code agent's structure and checks that the providers it names are in the runtime's composition. Provider-specific configuration is validated and credentials are resolved when a run acquires its provider client. Secret resolution can use explicit runtime secrets, environment variables, custom resolvers, or configuration.

| Setup path | Behavior |
| --- | --- |
| OpenAI, Azure OpenAI, Anthropic, Cohere, DashScope, Cerebras, DeepSeek, DeepInfra, Fireworks AI, SambaNova, Hyperbolic, OVHcloud AI Endpoints, Nscale, Venice.ai, Perplexity, Nebius Token Factory, NVIDIA NIM, SiliconFlow, Scaleway Generative APIs, Z.AI, MiniMax, Together AI, xAI, Groq, Moonshot, Google AI, Hugging Face, Mistral | Env-backed fluent and `Clients.Chat` setup can use the documented aliases. Missing credentials fail when a run first acquires that provider client, not during `BuildAsync()`. |
| LM Studio | Local fluent setup works without credentials when the LM Studio local server is running. Endpoint and optional API-key aliases are available for proxied or secured local setups. |
| Bedrock | Region env is accepted; credentials normally flow through the AWS SDK default credential chain. |
| Ollama | Endpoint env aliases apply to fluent `.WithOllama(...)`; JSON/config setup should include `Endpoint` when not using localhost. |
| ONNX Runtime | Local model paths are required for live inference. Compatible ONNX Runtime GenAI instruct models can opt into [structured tool calling](onnx-structured-tool-calling.md). |

See [Providers, Clients, And Secrets](../../concepts/providers-clients-and-secrets.md), [Provider Families](../../reference/provider-families.md), and [Provider Keys And Environment Variables](../../reference/provider-keys-and-env-vars.md).

For per-run provider/model switching, named static credentials, serialization rules,
and client-cache behavior, see [Runtime Provider Selection And Authentication](runtime-selection-and-authentication.md).
