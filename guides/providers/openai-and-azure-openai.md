# OpenAI And Azure OpenAI

The `HPD-Agent.Providers.OpenAI` package registers two provider keys:

- `openai` for OpenAI models.
- `azure-openai` for traditional Azure OpenAI resources.

Use `openai` when `ModelName` is an OpenAI model id. Use `azure-openai` when `ModelName` is an Azure OpenAI deployment name.

## OpenAI

Set an API key:

```bash
export OPENAI_API_KEY="..."
```

Then configure the agent with the fluent helper:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;

var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Write one sentence about OpenAI setup.");
Console.WriteLine(result.Text);
```

The equivalent `Clients.Chat` shape is:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "openai"
      },
      "modelName": "gpt-4o"
    }
  }
}
```

`Endpoint` can be used for a custom OpenAI-compatible endpoint. The API key alias is `OPENAI_API_KEY`; custom endpoint lookup follows the environment naming convention `OPENAI_ENDPOINT`. Credentials are resolved lazily when a run first acquires this provider client; a missing credential fails that run, not `BuildAsync()`.

The OpenAI provider package also contributes image generation, embeddings, hosted-file, and decision clients under the `openai` key. Configure those through the matching `Clients.ImageGeneration`, `Clients.Embeddings`, `Clients.HostedFiles`, or `Clients.Decision` family slot when your app needs them. Audio lives in the separate OpenAI audio provider package.

## Runtime Chat Options

Use HPD `ChatClientConfig` for normal model-call behavior. Agent-level defaults belong in `AgentConfig.Clients.Chat`; per-run overrides belong in `AgentRunConfig.Clients.Chat` (`ChatClientConfigOverrides`, which changes only the members it names).

Use `AgentRunConfig.Clients.Chat.Provider.Key` and `ModelName` for selection. Use runtime chat options for temperature, top-p, max output tokens, stop sequences, response format, tools, tool mode, seed, conversation id, and generic reasoning options.

## OpenAI Construction Options

`OpenAIProviderConfig` is for OpenAI-native client construction choices:

| Option | Purpose |
| --- | --- |
| `ChatApi` | Selects the SDK chat path: `Responses` by default, or `ChatCompletions` for deployments/models that need the older chat-completions API. |
| `OrganizationId` | Sets the OpenAI organization id on `OpenAIClientOptions`. |
| `ProjectId` | Sets the OpenAI project id on `OpenAIClientOptions`. |
| `UserAgentApplicationId` | Adds an app id to the SDK user agent. |
| `NetworkTimeoutMs` | Sets the SDK pipeline network timeout. |
| `EnableDistributedTracing` | Enables or disables SDK distributed tracing. |

In C#:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;

var assistant = new AgentConfig()
    .WithOpenAI("gpt-4.1", configure: openAI =>
    {
        openAI.ChatApi = OpenAIChatApi.ChatCompletions;
        openAI.ProjectId = "proj_...";
        openAI.UserAgentApplicationId = "hpdos";
    });
```

In stored config:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "openai"
      },
      "modelName": "gpt-4.1",
      "providerConfig": {
        "chatApi": "ChatCompletions"
      }
    }
  }
}
```

## Azure OpenAI

Set the traditional Azure OpenAI endpoint and API key:

```bash
export AZURE_OPENAI_ENDPOINT="https://YOUR-RESOURCE.openai.azure.com/"
export AZURE_OPENAI_API_KEY="..."
```

Then configure the agent with the deployment name:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;

var assistant = new AgentConfig()
    .WithAzureOpenAI(
        endpoint: "https://YOUR-RESOURCE.openai.azure.com/",
        apiKey: Environment.GetEnvironmentVariable("AZURE_OPENAI_API_KEY"),
        model: "YOUR-DEPLOYMENT-NAME");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Write one sentence about Azure OpenAI setup.");
Console.WriteLine(result.Text);
```

The equivalent `Clients.Chat` shape is:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "azure-openai"
      },
      "endpoint": "https://YOUR-RESOURCE.openai.azure.com/",
      "modelName": "YOUR-DEPLOYMENT-NAME"
    }
  }
}
```

Serializable `Clients.Chat` configuration deliberately contains no API key. Resolve
`azure-openai:ApiKey` through configuration or a secret resolver, use the
`AZURE_OPENAI_API_KEY` alias, or set `Provider.Authentication` to an
`ApiKeyProviderAuthentication` whose `SecretKey` points at the desired resolver
entry.

`azure-openai` means traditional Azure OpenAI. It is not the Azure AI Foundry-first path. Azure AI Projects / Foundry uses the `azure-ai` provider key and has different endpoint/auth requirements.

The Azure OpenAI provider package also contributes image generation, embeddings, and hosted-file clients under the `azure-openai` key. The model value is still a deployment name for model-scoped families.

`AzureOpenAIProviderConfig` is for Azure OpenAI client construction choices:

| Option | Purpose |
| --- | --- |
| `ChatApi` | Selects the SDK chat path: `Responses` by default, or `ChatCompletions` for deployments that need the older chat-completions API. |
| `ServiceVersion` | Selects the `AzureOpenAIClientOptions` service API version. |
| `Audience` | Sets the Entra authentication audience/scope, such as Azure Government. |
| `DefaultHeaders` | Adds default SDK request headers. |
| `DefaultQueryParameters` | Adds default SDK query parameters. |
| `UserAgentApplicationId` | Adds an app id to the SDK user agent. |
| `NetworkTimeoutMs` | Sets the SDK pipeline network timeout. |
| `EnableDistributedTracing` | Enables or disables SDK distributed tracing. |

```csharp
var assistant = new AgentConfig()
    .WithAzureOpenAI(
        endpoint: "https://YOUR-RESOURCE.openai.azure.com/",
        model: "YOUR-DEPLOYMENT-NAME",
        configure: azure =>
        {
            azure.ChatApi = OpenAIChatApi.ChatCompletions;
            azure.ServiceVersion = AzureOpenAIServiceVersion.V2025_04_01_Preview;
            azure.UserAgentApplicationId = "hpdos";
            azure.NetworkTimeoutMs = 120000;
        });
```

Stored config uses the same names:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "azure-openai"
      },
      "endpoint": "https://YOUR-RESOURCE.openai.azure.com/",
      "modelName": "YOUR-DEPLOYMENT-NAME",
      "providerConfig": {
        "chatApi": "ChatCompletions",
        "serviceVersion": "V2025_04_01_Preview",
        "userAgentApplicationId": "hpdos",
        "networkTimeoutMs": 120000
      }
    }
  }
}
```

## API Surface

HPD provider docs are organized by client family, not by provider-specific agent subclasses.

`Clients.Chat` is the normal text model path. Tools, permissions, middleware, sessions, threads, events, and hosting stay in HPD's runtime.

`Clients.HostedFiles` is used for provider-native file upload when the content upload strategy chooses hosted files. The framework content store remains the app-owned fallback or local path.

`Clients.Decision` gives code an `IDecisionClient` on OpenAI's Decisions API: it answers yes/no, choice and score questions with a probability for each allowed answer. The Azure OpenAI provider does not register this family. See [Decision clients](../../changelog/decision-clients.md).

OpenAI realtime audio is configured by the OpenAI audio provider under `Clients.Realtime`; it is separate from the chat provider and from finite speech-to-text.

## Setup Caveat

Provider validation checks API key, endpoint, and model values. Explicit API key, endpoint, and model values remain the clearest sample shape when you want configuration to be self-contained.
