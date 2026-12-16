# Decision clients

Agents have a tenth provider client family, `Decision`, for Microsoft.Extensions.AI's `IDecisionClient`. A decision client answers closed questions about an input (yes/no, pick one of a list, or rate on ordered levels) with a probability for every allowed answer, instead of generating text. It suits judges, classifiers, and routing.

Microsoft marks `IDecisionClient` experimental (`MEAI001`). The `HPD-Agent.Framework` package suppresses that warning in the projects that reference it, so no `#pragma` is needed; set `HpdAgentSuppressMeaiExperimentalWarnings` to `false` to see it. Five providers create one: `openai` on OpenAI's Decisions API, `google-ai` on the Gemini Decisions API (which also takes images, audio, video and documents), and `typesafe` (TypeSafe's Jev, in the new `HPD-Agent.Providers.TypeSafe` package), `openrouter` and `ollama` over the System One protocol.

```csharp
var assistant = new AgentConfig()
    .WithOpenAI("gpt-5-mini");
assistant = assistant.WithClientConfig(ProviderClientFamily.Decision, new DecisionClientConfig
{
    Provider = new ProviderReference { Key = "openai" },
    ModelName = "your-decision-model"
});

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("assistant", assistant)
    .BuildAsync();

await using var clients = await runtime.AcquireClientsAsync("assistant");
var decisions = await clients.GetDecisionClientAsync()
    ?? throw new InvalidOperationException("The agent has no decision client.");

var ticket = new SupportTicket("Charged twice", "I was billed twice this month.");
DecisionResponse response = await decisions.GetDecisionAsync(
    ticket,
    [
        new BinaryDecisionQuestion("refund", "Is the customer asking for a refund?"),
        new ChoiceDecisionQuestion("category",
        [
            new("billing", "Payment, invoice, or charge concerns."),
            new("technical", "Product defects, errors, or outages."),
        ]),
    ]);

record SupportTicket(string Subject, string Body);
```

The state is serialized with `AIJsonUtilities.DefaultOptions`; under Native AOT, pass the options of a source-generated context that includes the state type.

The family resolves like the others: the run's `Clients.Decision`, then the agent's client object, then its provider configuration, with the agent's client cache and credentials. Each call made inside a message turn reports a `ProviderOperationUsageEvent` of kind `ProviderOperationKind.Decision`. A child agent or workflow node uses its parent's decision client unless it selects its own (`AgentClientInheritance.Decision`, default `FallbackToParent`).

## System One providers

TypeSafe's Jev, OpenRouter, Ollama, DigitalOcean and self-hosted decision models answer one wire format, `POST /v1/systemone` (OpenRouter's Decisions API, `/api/alpha/decisions`, takes the same body). HPD's `SystemOneDecisionClient` speaks it as a plain Microsoft.Extensions.AI `IDecisionClient`, and the `typesafe`, `openrouter` and `ollama` providers create it:

```csharp
var assistant = new AgentConfig()
    .WithOpenAI("gpt-5-mini")
    .WithTypeSafe(model: "jev-latest");   // TYPESAFE_API_KEY
```

For `openrouter` or `ollama`, set `Clients.Decision` with that provider and a `ModelName`. Images go as each backend takes them: TypeSafe and OpenRouter `assets` (PNG or JPEG), with TypeSafe's images header; Ollama `images`, which also take WAV audio. Every question needs instructions, and media by URL is refused, before a request is sent. Jev's limits (255 candidates, 10 score levels) and Ollama's (64 questions as well) are checked the same way. `TypeSafeProviderConfig.LongContext` turns on Jev's 262k-token mode. OpenRouter's response `id`, `provider` and `cost` are in `DecisionResponse.AdditionalProperties`. A refused question comes back as an `UnansweredDecisionAnswer` whose `Reason` is `Refusal`. A response whose probabilities leave out an option, do not sum to one within their rounding, or fall outside zero to one is an `InvalidOperationException`. See [TypeSafe (Jev)](../guides/providers/typesafe.md) for the full mapping.

## Google

`google-ai` with a `ModelName` such as `gemini-decision-1` in `Clients.Decision` sends each call to `https://generativelanguage.googleapis.com/v1beta/decisions` with the Gemini API key, through the Google_GenerativeAI SDK's `DecisionsClient` (the provider now uses Google_GenerativeAI 4.2.0). HPD's `GoogleDecisionClient` sends `State` then `Contents` as the input, with images, audio, video and documents as data, HTTPS addresses or Files API files, and sends each question under a generated id (`q0`, `q1`, …) because the endpoint restricts ids. It checks the endpoint's limits (1000 questions, 2 to 255 candidates and levels, 128-character candidate ids without control characters or surrounding whitespace) before sending, and requires probabilities to sum to one within float error. Input Google's safety filters block leaves every question unanswered with `GoogleDecisionClient.InputBlocked`. Usage includes cached and thought tokens and tokens per modality. See [Google AI](../guides/providers/google-ai.md#decisions).

To expose a decision to the model as a tool, build a Microsoft.Extensions.AI `DecisionDefinition<TResult>` and call `definition.AsAIFunction<TState>(decisions)`.

## Added

| Before | After |
| --- | --- |
| — | `ProviderClientFamily.Decision` and `ProviderOperationKind.Decision` (both appended, so existing values keep their numbers) |
| — | `AgentClientsConfig.Decision` (`DecisionClientConfig`), `clients.decision` in JSON |
| — | `DecisionClientConfig.ProviderOptions` (`IDecisionProviderOptions`), `Override`, `Middleware` |
| — | `AgentConfig.UseDecisionClientMiddleware(Func<IDecisionClient, IServiceProvider?, IDecisionClient>)` |
| — | `AgentClientSet.GetDecisionClientAsync()`, null when the agent has none |
| — | `AgentClientInheritance.Decision`, `"decision"` in a workflow run config's client inheritance |
| — | `SystemOneDecisionClient` and `DecisionRequestLimits` (`HPD.Agent.Providers`); `GoogleDecisionClient` (`HPD.Agent.Providers.GoogleAI`) |
| — | `HPD-Agent.Providers.TypeSafe` package: provider key `typesafe`, `AgentConfig.WithTypeSafe(...)`, `TYPESAFE_API_KEY` |
| `ollama`, `openrouter` and `google-ai` had chat only | All three also provide `Clients.Decision` |
| `MEAI001` needed a `#pragma` or `NoWarn` | Suppressed by the package; `HpdAgentSuppressMeaiExperimentalWarnings=false` restores it |

## Microsoft.Extensions.AI 11.1

The framework moves from Microsoft.Extensions.AI 10.11 to 11.1, and from OpenAI 2.14 to 2.15. Two changes are visible to applications:

- An OpenAI Responses chat client reports a `FinishReason` on a completed non-streaming response (`Stop`, or `ToolCalls` when it called a function). Before, it could report none.
- `OpenTelemetryChatClient` records `gen_ai.response.finish_reasons` and `gen_ai.request.stop_sequences` as string arrays. Before, they were strings such as `["stop"]`. Update trace queries that matched the string form.

## Usage of non-chat clients

Image-generation, embedding, hosted-file and decision clients an agent resolves from its provider now report a `ProviderOperationUsageEvent` for each call inside a message turn, as chat and realtime responses do. Before, these calls reported no usage. The agent's client middleware wraps the accounted client. A client object you supply through `Override` is not wrapped.

Microsoft.Extensions.AI 11 needs the 11.0.1 `Microsoft.Extensions.*.Abstractions`, `System.Text.Json` and `System.Numerics.Tensors` packages, on net10.0 too.
