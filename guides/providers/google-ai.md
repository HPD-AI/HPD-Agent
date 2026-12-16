# Google AI

The Google AI provider uses provider key `google-ai` and the `HPD-Agent.Providers.GoogleAI` package. `ModelName` is a Gemini model id.

Set either supported API key alias:

```bash
export GOOGLE_API_KEY="..."
# or
export GEMINI_API_KEY="..."
```

Use fluent setup first:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.GoogleAI;

var assistant = new AgentConfig()
    .WithGoogleAI(model: "gemini-2.0-flash");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Write one sentence about Google AI setup.");
Console.WriteLine(result.Text);
```

Runtime chat behavior such as temperature, top-p, top-k, max output tokens, stop sequences, JSON output, tools, and reasoning belongs in `Clients.Chat` or per-run `AgentRunConfig.Clients.Chat`:

```csharp
var assistant = new AgentConfig()
    .WithGoogleAI(model: "gemini-2.0-flash");
```

`GoogleAIProviderConfig` is for Google-native provider construction:

```csharp
var assistant = new AgentConfig()
    .WithGoogleAI(
        model: "gemini-2.0-flash",
        configure: google =>
        {
            google.ApiVersion = "v1beta";
        });
```

For Vertex AI:

```csharp
var assistant = new AgentConfig()
    .WithGoogleAI(
        model: "gemini-2.0-flash",
        configure: google =>
        {
            google.Platform = GoogleAIPlatform.VertexAI;
            google.ProjectId = "my-project";
            google.Region = "us-central1";
            google.ApiVersion = "v1beta1";
            google.CredentialsFile = "/path/to/application_default_credentials.json";
        });
```

Use `ExpressMode = true` for Vertex AI Express mode. Express mode uses API-key authentication, so configure an API key the same way as the Gemini Developer API path.

## Construction Options

`GoogleAIProviderConfig` is for Google-native client construction and authentication setup:

| Option | Purpose |
| --- | --- |
| `Platform` | Selects the Google adapter. `GeminiDeveloperApi` uses the Gemini Developer API with API-key auth; `VertexAI` uses Vertex AI. |
| `ApiVersion` | Selects the Google API version, such as `v1`, `v1beta`, or `v1beta1`. |
| `ProjectId` | Google Cloud project id for Vertex AI. |
| `Region` | Google Cloud region for Vertex AI, such as `us-central1` or `global`. |
| `ExpressMode` | Enables Vertex AI Express mode. Express mode uses API-key authentication. |
| `CredentialsFile` | Path to an Application Default Credentials JSON file for Vertex AI. |
| `ValidateAccessToken` | Controls whether the underlying adapter validates supplied access tokens. Defaults to `true`. |

The equivalent `Clients.Chat` shape is:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "google-ai"
      },
      "modelName": "gemini-2.0-flash"
    }
  }
}
```

With provider configuration:

```json
{
  "clients": {
    "chat": {
      "provider": {
        "key": "google-ai"
      },
      "modelName": "gemini-2.0-flash",
      "providerConfig": {
        "platform": "VertexAI",
        "projectId": "my-project",
        "region": "us-central1",
        "apiVersion": "v1beta1",
        "credentialsFile": "/path/to/application_default_credentials.json"
      }
    }
  }
}
```

Prefer `GOOGLE_API_KEY` or `GEMINI_API_KEY` for Gemini Developer API credentials. `GOOGLE_AI_API_KEY` is also registered as the HPD provider-key convention alias.

## Decisions

The `google-ai` provider also gives an agent a decision client (`Clients.Decision`) on the Gemini Decisions API, `POST https://generativelanguage.googleapis.com/v1beta/decisions`, served by the `gemini-decision-1` model. It answers yes/no, choice and score questions about text, images, audio, video and documents, with a calibrated probability for every answer, and bills input tokens only:

```csharp
var assistant = new AgentConfig().WithGoogleAI("gemini-2.5-flash");
assistant = assistant.WithClientConfig(ProviderClientFamily.Decision, new DecisionClientConfig
{
    Provider = assistant.Clients!.Chat!.Provider,
    ModelName = "gemini-decision-1"
});

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();
await using var clients = await runtime.AcquireClientsAsync("assistant");
var decisions = await clients.GetDecisionClientAsync();

var response = await decisions!.GetDecisionAsync(new DecisionRequest(
[
    new ChoiceDecisionQuestion("fruit",
        [new DecisionCandidate("kiwi", "A kiwi."), new DecisionCandidate("apple", "An apple."), new DecisionCandidate("other", "Anything else.")],
        "Which fruit is in the photo?")
])
{
    Contents = [new TextContent("Photo from the customer:"), new DataContent(photoBytes, "image/jpeg")]
});
```

`ModelName` is required. Decisions use the Gemini API key (`x-goog-api-key`); `ApiVersion` in the decision family's `ProviderConfig` selects the version, `v1beta` by default. The Decisions API is on the Gemini Developer API only: Google has not yet released it on Vertex AI, nor for the Batch API, context caching, or Flex and Priority inference.

### Input

`DecisionRequest.State` comes first, as text, then `Contents` in order. Text-only input is sent as one string; input with media is sent as text and media blocks.

| Content | Sent as |
| --- | --- |
| `TextContent` | Text. |
| `DataContent` with an `image/`, `audio/`, `video/` or document type (`application/pdf`, Word, Excel, PowerPoint, OpenDocument) | Inline base64 `data`. Up to 100 MB per request, 50 MB for PDFs. |
| `UriContent` with an `https` address | `uri`: a public or signed address (up to 15 MB), a Files API file's address, or a YouTube address for video. `gs://` addresses are refused. |
| `HostedFileContent` | `uri` of a Files API file; an id such as `files/abc` becomes its address. Set `MediaType`. |

Anything else, `application/octet-stream`, and types such as `text/csv` are refused before a request is sent. Set `AdditionalProperties["resolution"]` on an image, video or document to `low`, `medium` or `high`, or `ultra_high` for images; audio takes none.

### Questions

Every question needs instructions; instructions and descriptions are text only. Each question is sent as `q0`, `q1`, … because the endpoint takes ids of letters, digits, `_` and `-` only, and its answer is read back by that id. These limits are checked before a request is sent:

- 1 to 1000 questions;
- 2 to 255 candidates per choice question, 2 to 255 levels per score question (Google recommends 2 to 10);
- candidate ids of at most 128 characters, with no control characters and no leading or trailing whitespace.

Choice probabilities always spread over the candidates you give, so add a catch-all such as `other` when the input may fit none. The endpoint sorts candidate ids before evaluating, so exact ties go to the alphabetically first id.

### Answers

Answers map as for [TypeSafe (Jev)](typesafe.md#how-requests-are-sent), including `confidence` and the score `legend` in `AdditionalProperties`. Yes/no probabilities fall between 0.01 and 0.99, so a threshold above 0.99 never matches. A score is the probability-weighted mean of the level indexes, so it can fall between levels.

The endpoint sends unrounded probabilities, so a distribution that does not sum to one within float error is an error. The response names no model, so `DecisionResponse.ModelId` is the model asked.

When Google's safety filters block the input, whether as `prompt_feedback.block_reason` or as a 400 error with a safety code (`safety`, `prohibited_content`, `blocklist`, `image_safety`, `content_blocked`), every answer is `UnansweredDecisionAnswer` with `Reason` `GoogleDecisionClient.InputBlocked`, and `AdditionalProperties` holds `block_reason` and `block_reason_message`. Other errors throw `HttpRequestException` with the status code; when Google sent an error body, its `InnerException` is the SDK's `ApiException`, which the provider's error handler classifies as it does for chat.

`Usage` has input tokens, cached tokens (`CachedInputTokenCount`) and thought tokens (`ReasoningTokenCount`) when sent; output tokens are always 0. `AdditionalCounts` has tokens per modality, such as `text_prompt_tokens`, `image_prompt_tokens` and `image_cached_tokens`.

### Using the client directly

`GoogleDecisionClient` (namespace `HPD.Agent.Providers.GoogleAI`) sends requests through the Google_GenerativeAI SDK's `DecisionsClient`. `DecisionResponse.RawRepresentation` is the SDK's `CreateDecisionResponse`, and `GetService<DecisionsClient>()` returns the SDK client. Create one with an API key, or with an SDK platform adapter and your own `HttpClient`:

```csharp
using var decisions = new GoogleDecisionClient(apiKey, "gemini-decision-1");

using var proxied = new GoogleDecisionClient(
    new GoogleAIPlatformAdapter(apiKey, "v1beta"),
    httpClient,                                   // its headers are sent; it is not disposed
    "gemini-decision-1",
    endpoint: new Uri("https://gemini-proxy.example.com/"));
```

Through the provider, `Endpoint` and `CustomHeaders` on the decision client's config apply the same way. A `RawRepresentationFactory` that returns a `JsonObject` adds its fields to the request body; it cannot replace `questions`.
