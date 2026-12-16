# TypeSafe (Jev)

The TypeSafe provider uses provider key `typesafe` and the `HPD-Agent.Providers.TypeSafe` package. It provides only a decision client (`Clients.Decision`), for TypeSafe's Jev: a model that answers yes/no, choice and score questions with a probability for each answer instead of writing text. Pair it with another provider for the agent's chat model.

Set an API key:

```bash
export TYPESAFE_API_KEY="..."
```

Select Jev as the agent's decision client:

```csharp
using HPD.Agent;
using HPD.Agent.Providers.OpenAI;
using HPD.Agent.Providers.TypeSafe;
using Microsoft.Extensions.AI;

var assistant = new AgentConfig()
    .WithOpenAI("gpt-5-mini")
    .WithTypeSafe(model: "jev-latest");

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

await using var clients = await runtime.AcquireClientsAsync("assistant");
var decisions = await clients.GetDecisionClientAsync()
    ?? throw new InvalidOperationException("The agent has no decision client.");

var response = await decisions.GetDecisionAsync(new DecisionRequest(
[
    new BinaryDecisionQuestion("refund", "Is the customer asking for a refund?"),
    new ScoreDecisionQuestion("urgency",
    [
        new DecisionScoreLevel("low", "Can wait a week."),
        new DecisionScoreLevel("normal", "Needs an answer today."),
        new DecisionScoreLevel("high", "Needs an answer now.")
    ], "How urgent is this ticket?")
])
{
    Contents = [new TextContent("My order arrived broken and I want my money back.")]
});

var refund = (BinaryDecisionAnswer)response.GetAnswer("refund");
Console.WriteLine($"Refund: {refund.TrueProbability:P0}");
```

The equivalent `Clients.Decision` shape is:

```csharp
assistant = assistant.WithClientConfig(ProviderClientFamily.Decision, new DecisionClientConfig
{
    Provider = new ProviderReference
    {
        Key = "typesafe",
        Authentication = new ApiKeyProviderAuthentication { SecretKey = "typesafe:ApiKey" }
    },
    ModelName = "jev-latest"
});
```

In JSON, it is `clients.decision` with `"provider": { "key": "typesafe" }`.

## How requests are sent

Jev answers over the System One protocol: each call is one `POST https://api.typesafe.ai/v1/systemone` with the input as `state` and each question by its id. Set `Endpoint` to send them elsewhere. HPD's `SystemOneDecisionClient` builds the request and maps the answers back to Microsoft.Extensions.AI:

| Microsoft.Extensions.AI | Jev |
| --- | --- |
| `BinaryDecisionQuestion`, its true and false descriptions | a `noul` question and its `criteria` |
| `ChoiceDecisionQuestion` candidates | a `choice` question's `criteria`, by candidate id |
| `ScoreDecisionQuestion` levels | a `score` question's `criteria`, in level order |
| `DecisionOptions.ModelId` | `model`, else the configured `ModelName` |
| image `DataContent` (PNG or JPEG) in `DecisionRequest.Contents` | an `assets` entry, whose placeholder stands in `state` where the image was, sent with `TypeSafe-Danger-Zone-Images: true` |
| a `JsonObject` from `DecisionOptions.RawRepresentationFactory` | merged into the request body |

Jev has no temperature, seed or other sampling setting, and the client sends none. A choice or score answer's native confidence is in `AdditionalProperties["confidence"]`, and a score answer's level labels in `AdditionalProperties["legend"]`, keyed by level id. A question Jev refuses, or leaves out, comes back as an `UnansweredDecisionAnswer`; a refusal's `Reason` is `DecisionUnansweredReason.Refusal`. Each call made inside a message turn reports a `ProviderOperationUsageEvent` of kind `ProviderOperationKind.Decision`.

## Limits

- Images are PNG or JPEG data. Other image types, images given by URL or as hosted files, and images in instructions or descriptions are refused before the request is sent. TypeSafe also limits each image to 16 MiB and 280 to 1568 pixels a side, and a request to 32 MiB.
- Every question needs instructions. A question without them is refused before the request is sent.
- At most 255 candidates per choice question and 10 levels per score question, checked before the request is sent.
- A request takes 64k tokens, and 32k for the input plus any one question; past that the API returns an error. Set `LongContext = true` on `TypeSafeProviderConfig` to send `TypeSafe-Danger-Zone-Long-Context: true`, which raises the limit to 262,144 tokens with a slower model.
- `jev-latest` moves with each release. Once you tune a threshold against its probabilities, pin the version you tuned (for example `jev-1.14.0`). The response's `model` is the version that answered, in `DecisionResponse.ModelId`.

A response whose probabilities leave out an option, do not sum to one within their rounding, or fall outside zero to one is an error rather than an answer.

## Other System One backends

The same protocol is served by OpenRouter and by Ollama, so `Clients.Decision` with provider key `openrouter` or `ollama` sends the same requests to those servers. OpenRouter's go to its Decisions API, `https://openrouter.ai/api/alpha/decisions`, which serves every decision model it lists, takes images as `assets` the way TypeSafe does, and adds the response's `id`, `provider`, and usage `cost` and `is_byok`, which are in `DecisionResponse.AdditionalProperties` under those names. Ollama takes images, and WAV audio for audio models, in its `images` field, and at most 64 questions. Fields only one backend has, such as Ollama's `keep_alive` or OpenRouter's `provider` routing, `session_id`, `user` and `trace`, go in a `JsonObject` from `RawRepresentationFactory`. For another server that speaks System One, create the client yourself and give it to the agent as a client object:

```csharp
var http = new HttpClient();
http.DefaultRequestHeaders.Authorization = new("Bearer", apiKey);
assistant = assistant.WithClientConfig(ProviderClientFamily.Decision, new DecisionClientConfig
{
    Override = ClientOverride<IDecisionClient>.Borrow(
        new SystemOneDecisionClient(http, new Uri("https://decisions.example.com"), "my-server", "clm-latest"))
});
```

The client sends text only unless you pass `media`: `SystemOneMedia.Assets` for TypeSafe's `assets`, or `SystemOneMedia.Images` for Ollama's `images`. `mediaHeaders` are sent only with requests that carry media, and `requestUri` sends requests to an address other than `{baseUri}/v1/systemone`.

A borrowed client stays yours: dispose the `HttpClient` when you are done with it.
