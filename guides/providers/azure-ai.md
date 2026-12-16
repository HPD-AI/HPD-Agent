# Azure AI

The Azure AI provider uses provider key `azure-ai` and the `HPD-Agent.Providers.AzureAI` package. Use it for Azure AI Projects / Foundry endpoints and for direct Azure OpenAI-compatible endpoints when you want the Azure AI provider's authentication behavior.

For traditional Azure OpenAI resource setup through the OpenAI provider package, see [OpenAI And Azure OpenAI](openai-and-azure-openai.md).

## Setup

Set the project endpoint:

```bash
export AZURE_AI_ENDPOINT="https://YOUR-ACCOUNT.services.ai.azure.com/api/projects/YOUR-PROJECT"
```

For Azure AI Projects / Foundry endpoints, use OAuth through `DefaultAzureCredential`. Configure your normal Azure identity for the host environment.

```csharp
using Azure.Identity;
using HPD.Agent;
using HPD.Agent.Providers;
using HPD.Agent.Providers.AzureAI;

var assistant = new AgentConfig()
    .WithAzureAI(
        endpoint: "https://YOUR-ACCOUNT.services.ai.azure.com/api/projects/YOUR-PROJECT",
        model: "YOUR-DEPLOYMENT-NAME",
        authentication: new ExternalIdentityProviderAuthentication
        {
            CredentialName = "azure-default"
        });

await using var runtime = await new AgentRuntimeBuilder()
    .AddProviderExternalIdentity(
        new ProviderExternalIdentityRegistration<DefaultAzureCredential>(
            "azure-default",
            () => new DefaultAzureCredential()))
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Write one sentence about Azure AI setup.");
Console.WriteLine(result.Text);
```

The equivalent `Clients.Chat` shape is:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "azure-ai",
        "authentication": {
          "type": "external-identity",
          "credentialName": "azure-default"
        }
      },
      "endpoint": "https://YOUR-ACCOUNT.services.ai.azure.com/api/projects/YOUR-PROJECT",
      "modelName": "YOUR-DEPLOYMENT-NAME"
    }
  }
}
```

## Authentication

Authentication is selected atomically on `Provider.Authentication`:

| Selection | Behavior |
| --- | --- |
| `ExternalIdentityProviderAuthentication` | Selects a host-registered SDK credential such as `DefaultAzureCredential`. Required for Azure AI Projects / Foundry endpoints. |
| `ApiKeyProviderAuthentication` | Selects a resolver key such as `azure-ai:ApiKey`. Only valid for direct Azure OpenAI-compatible endpoints. |
| Fluent literal API-key overload | Keeps a process-local copy of the key on the definition for direct Azure OpenAI-compatible endpoints. The runtime registers it when it builds the agent; a definition carrying a literal key cannot be stored or serialized. |

Azure AI Projects / Foundry endpoints use `services.ai.azure.com` with `/api/projects/` and require OAuth. Passing an API key for that endpoint shape is invalid.

External identities are runtime-wide. Register each one on `AgentRuntimeBuilder` with `AddProviderExternalIdentity(...)`, as in the setup example; a definition selects it by `CredentialName`. The examples below select `azure-workload`, which the runtime registers the same way.

## Runtime Chat Options

Use HPD `ChatClientConfig` for normal model-call behavior. Agent-level defaults belong in `AgentConfig.Clients.Chat`; per-run overrides belong in `AgentRunConfig.Clients.Chat` (`ChatClientConfigOverrides`, which changes only the members it names).

Use `AgentRunConfig.Clients.Chat.Provider.Key` and `ModelName` for selection. Use runtime chat options for temperature, top-p, max output tokens, stop sequences, response format, tools, tool mode, seed, and generic reasoning options.

Azure AI uses the Azure OpenAI chat-completions client through Microsoft.Extensions.AI. `Reasoning.Effort` is the portable reasoning option on this path. Reasoning summary output is a Responses-client feature and is not exposed by this provider path.

```csharp
var assistant = new AgentConfig()
    .WithAzureAI(
        endpoint: "https://YOUR-ACCOUNT.services.ai.azure.com/api/projects/YOUR-PROJECT",
        model: "YOUR-DEPLOYMENT-NAME",
        authentication: new ExternalIdentityProviderAuthentication
        {
            CredentialName = "azure-workload"
        },
        configure: azure =>
        {
        });
```

## Construction Options

`AzureAIProviderConfig` is for Azure SDK client construction:

| Option | Purpose |
| --- | --- |
| `ProjectServiceVersion` | Selects the Azure AI Projects SDK service version. |
| `OpenAIServiceVersion` | Selects the downstream Azure OpenAI SDK service version. |
| `OpenAIConnectionId` | Selects the project connection id used to locate the Azure OpenAI connection. |
| `OpenAIAudience` | Sets the downstream Azure OpenAI Entra audience/scope. |
| `OpenAIDefaultHeaders` | Adds default downstream Azure OpenAI request headers. |
| `OpenAIDefaultQueryParameters` | Advanced escape hatch for default downstream Azure OpenAI query parameters. Prefer `OpenAIServiceVersion` instead of setting `api-version` here. |
| `UserAgentApplicationId` | Adds an app id to Azure SDK user agents. |
| `NetworkTimeoutMs` | Sets Azure SDK pipeline network timeout. |
| `EnableDistributedTracing` | Enables or disables Azure SDK distributed tracing. |

```csharp
var assistant = new AgentConfig()
    .WithAzureAI(
        endpoint: "https://YOUR-ACCOUNT.services.ai.azure.com/api/projects/YOUR-PROJECT",
        model: "YOUR-DEPLOYMENT-NAME",
        authentication: new ExternalIdentityProviderAuthentication
        {
            CredentialName = "azure-workload"
        },
        configure: azure =>
        {
            azure.ProjectServiceVersion = AzureAIProjectServiceVersion.V1;
            azure.OpenAIServiceVersion = AzureAIOpenAIServiceVersion.V2025_04_01_Preview;
            azure.OpenAIConnectionId = "Azure.AI.OpenAI.AzureOpenAIClient";
            azure.UserAgentApplicationId = "hpdos";
            azure.NetworkTimeoutMs = 120000;
            azure.EnableDistributedTracing = true;
        });
```

Stored config uses the same option names:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "azure-ai",
        "authentication": {
          "type": "external-identity",
          "credentialName": "azure-workload"
        }
      },
      "endpoint": "https://YOUR-ACCOUNT.services.ai.azure.com/api/projects/YOUR-PROJECT",
      "modelName": "YOUR-DEPLOYMENT-NAME",
      "providerConfig": {
        "projectServiceVersion": "V1",
        "openAIServiceVersion": "V2025_04_01_Preview",
        "openAIConnectionId": "Azure.AI.OpenAI.AzureOpenAIClient",
        "userAgentApplicationId": "hpdos",
        "networkTimeoutMs": 120000,
        "enableDistributedTracing": true
      }
    }
  }
}
```

## Direct Azure OpenAI-Compatible Endpoints

`azure-ai` can also create a chat client for a direct Azure OpenAI-compatible endpoint:

```bash
export AZURE_AI_ENDPOINT="https://YOUR-RESOURCE.openai.azure.com/"
export AZURE_AI_API_KEY="..."
```

```csharp
var assistant = new AgentConfig()
    .WithAzureAI(
        endpoint: "https://YOUR-RESOURCE.openai.azure.com/",
        model: "YOUR-DEPLOYMENT-NAME",
        apiKey: Environment.GetEnvironmentVariable("AZURE_AI_API_KEY"));
```

Use `azure-openai` when you want the traditional Azure OpenAI provider key and the OpenAI provider package's image, embeddings, and hosted-file family support. Use `azure-ai` when your setup starts from an Azure AI Projects / Foundry endpoint.
