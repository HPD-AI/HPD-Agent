# Batch Evals

Batch evals are the shortest path from "does this agent still behave?" to a repeatable regression check. Start with one deterministic case, make the output visible, then wire the same run into CI.

The examples below are grounded in the current `HPD-Agent.Evaluations` source: the quick `runtime.EvaluateAsync(...)` helpers build a `Dataset<string>` for you, then call `RunEvals.ExecuteAsync(...)`. `RunEvals.ExecuteAsync(...)` runs each dataset case through one agent of an `AgentRuntime` (the default agent, or the one `RunEvalsOptions.AgentId` names), evaluates the captured turn, returns an `EvaluationReport`, and disables live evaluators for that batch turn so the evaluator list you pass to the batch run is the report source of truth.

## Add References

For an app or test project that consumes packages:

```bash
dotnet add package HPD-Agent.Evaluations --version 0.9.7
```

```xml
<ItemGroup>
  <PackageReference Include="HPD-Agent.Evaluations" Version="0.9.7" />
</ItemGroup>
```

Common imports for a first deterministic batch eval:

```csharp
using HPD.Agent;
using HPD.Agent.Evaluations;
using HPD.Agent.Evaluations.Batch;
using HPD.Agent.Evaluations.Evaluators.Deterministic;
using HPD.Agent.Evaluations.Integration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using System.Runtime.CompilerServices;
```

Add `using HPD.Agent.Evaluations.Storage;` when you persist scores to a store.
Add `using HPD.Agent.Evaluations.Evaluators.LlmJudge;` when you use judge evaluators such as `AspectCriticEvaluator`.

## Run One Locally

This sample uses a fixed `IChatClient`, so it runs without a model key and is safe to paste into a console app, test, or scratch file. Swap the fixed client for your provider-backed client after the batch wiring works.

```csharp
var evalAgent = new AgentConfig()
    .WithName("EvalAgent")
    .WithChatClient(new FixedResponseChatClient("Paris"));

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("eval-agent", evalAgent)
    .BuildAsync();

var report = await runtime.EvaluateAsync(
    [("What is the capital of France?", "Paris")],
    [Eval.EqualsGroundTruth(), Eval.Contains("Paris")],
    experimentName: "local-smoke");

report.Print();
Console.WriteLine(report.ToJson());

if (report.HasPolicyViolations)
{
    throw new InvalidOperationException(report.FormatPolicyViolations());
}

sealed class FixedResponseChatClient(string responseText) : IChatClient
{
    public ChatClientMetadata Metadata => new("FixedResponseChatClient");

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(new ChatResponse(
            [new ChatMessage(ChatRole.Assistant, responseText)]));

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        yield return new ChatResponseUpdate
        {
            Contents = [new TextContent(responseText)],
            FinishReason = ChatFinishReason.Stop,
        };
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
```

Expected console shape:

```text
=== local-smoke ===
  Equals Ground Truth: pass=100.0%  avg=0.000
  Output Contains: pass=100.0%  avg=0.000
```

`ToJson()` also includes the experiment name, cases, metric values, task duration, provider/model fields when known, and `infrastructure_error_rate`.

For larger suites, explicit datasets give you stable case ids, dataset versions, metadata, YAML/JSON loading, and dataset registration:

```csharp
var dataset = new Dataset<string>
{
    DatasetId = "capital-smoke",
    Version = "1",
    Cases =
    [
        new EvalCase<string>
        {
            CaseId = "france-capital",
            Name = "france-capital",
            Version = "1",
            Input = "What is the capital of France?",
            GroundTruth = "Paris",
        },
    ],
};

var report = await RunEvals.ExecuteAsync(
    runtime,
    dataset,
    evaluators: [Eval.EqualsGroundTruth(), Eval.Contains("Paris")],
    experimentName: "local-smoke");
```

## Fail CI On Regressions

Deterministic evaluators default to `MustAlwaysPass` in batch runs. That means a
failed `Eval.Contains`, `Eval.EqualsGroundTruth`, tool-call assertion, JSON shape
assertion, or similar built-in deterministic evaluator adds a policy violation.

xUnit style:

```csharp
[Fact]
public async Task Capital_eval_still_passes()
{
    var report = await RunEvals.ExecuteAsync(
        runtime,
        dataset,
        evaluators: [Eval.EqualsGroundTruth(), Eval.Contains("Paris")],
        experimentName: "capital-ci");

    Assert.Empty(report.Failures);
    Assert.False(report.HasPolicyViolations, report.FormatPolicyViolations());
    Assert.Equal(1.0, report.PassRate("Output Contains"));
}
```

NUnit style:

```csharp
Assert.That(report.Failures, Is.Empty);
Assert.That(report.HasPolicyViolations, Is.False, report.FormatPolicyViolations());
Assert.That(report.PassRate("Output Contains"), Is.EqualTo(1.0));
```

For CI artifacts, write both machine-readable JSON and human-readable HTML:

```csharp
Directory.CreateDirectory("artifacts/evals");
await File.WriteAllTextAsync("artifacts/evals/capital-ci.json", report.ToJson());
await report.WriteHtmlAsync("artifacts/evals/capital-ci.html");
```

The HTML report contains a metric summary, per-case rows, failures, and policy violation details.

## Move Cases To YAML

When the case list grows, keep evaluators in code or use the supported short forms in YAML. YAML parsing requires a delegate for the typed `input`.

```yaml
dataset_id: capital-smoke
version: "1"
evaluators:
  - EqualsGroundTruth
  - OutputContains: Paris
cases:
  - case_id: france-capital
    name: france-capital
    version: "1"
    input: What is the capital of France?
    ground_truth: Paris
    metadata:
      area: geography
```

```csharp
using System.Text.Json.Nodes;

var yaml = await File.ReadAllTextAsync("capital-smoke.yaml");
var dataset = Dataset<string>.FromYaml(
    yaml,
    node => node?.GetValue<string>() ?? string.Empty);

var report = await RunEvals.ExecuteAsync(
    runtime,
    dataset,
    experimentName: "capital-yaml");
```

Supported YAML evaluator names are explicit factory mappings, not arbitrary type loading. For a first run, prefer `EqualsGroundTruth`, `OutputContains`, `ContainsAny`, `ContainsAll`, `IContains`, `StartsWith`, `WordCount`, `JsonValidity`, `ToolWasCalled`, and other built-ins already handled by the dataset evaluator factory.

## Run Against A Real Agent

The batch API does not require a special eval agent. Pass your application's runtime to `RunEvals.ExecuteAsync(...)` and name the agent under test with `RunEvalsOptions.AgentId`; when it is null, the runtime's default agent runs.

```csharp
var support = new AgentConfig()
    .WithName("SupportAgent")
    .WithChatClient(appChatClient);

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("support", support)
    .BuildAsync();

var report = await RunEvals.ExecuteAsync(
    runtime,
    dataset,
    evaluators: [Eval.Contains("refund policy")],
    options: new RunEvalsOptions<string>
    {
        AgentId = "support",
        BaseRunConfig = new AgentRunConfig
        {
            Clients = new AgentClientsConfigOverrides
            {
                Chat = new ChatClientConfigOverrides
                {
                    Provider = new HPD.Agent.Providers.ProviderReference { Key = "openai" },
                    ModelName = "gpt-5-mini"
                }
            },
        },
        Concurrency = 4,
        Repeat = 1,
    },
    experimentName: "support-regression");
```

Use `Concurrency` for larger deterministic datasets. Use `Repeat` when you intentionally want to observe model variance. Keep `Repeat = 1` for strict CI unless the assertion logic accounts for repeated cases.

## Persist Scores

Use `PersistResults` when you want score records and run records outside the returned report:

```csharp
var store = new InMemoryScoreStore();

var report = await RunEvals.ExecuteAsync(
    runtime,
    dataset,
    evaluators: [Eval.Contains("Paris")],
    options: new RunEvalsOptions<string>
    {
        PersistResults = true,
        ScoreStore = store,
        OnCaseComplete = (evalCase, singleCaseReport) =>
        {
            Console.WriteLine($"{evalCase.CaseId}: {singleCaseReport.Cases.Count}");
        },
    },
    experimentName: "local-smoke");
```

`InMemoryScoreStore` is a local/dev store. Use application storage when you need durable history. Persisted records include dataset and case provenance when `DatasetId`, dataset `Version`, `CaseId`, and case `Version` are set.

## Add Judge Evaluators Later

Deterministic evaluators do not need judge configuration. LLM judge and safety evaluators do.

```csharp
var report = await RunEvals.ExecuteAsync(
    runtime,
    dataset,
    evaluators: [new AspectCriticEvaluator("The answer is correct and concise.")],
    options: new RunEvalsOptions<string>
    {
        JudgeConfig = new EvaluationJudgeRunConfig
        {
            Chat = new ChatClientConfig
            {
                Override = ClientOverride<IChatClient>.Borrow(judgeChatClient)
            },
        },
    },
    experimentName: "judge-smoke");
```

Treat judge metrics as quality signals unless your own policy defines a threshold. Batch defaults deterministic evaluators to `MustAlwaysPass` and non-deterministic evaluators to trend tracking.

## Common Errors

`No ChatConfiguration was provided. An IChatClient is required for judge evaluation.`  
You used a judge evaluator such as `AspectCriticEvaluator` without
`RunEvalsOptions.JudgeConfig`. Supply `EvaluationJudgeRunConfig.Chat`, inherit a
resolved chat client, or use deterministic evaluators for the first CI check.

`Unknown evaluator '...'` from YAML loading.  
YAML evaluator names must be one of the supported factory mappings. If you wrote a custom evaluator, construct it in code and pass it to `RunEvals.ExecuteAsync(...)`.

`already registered with different content` when using a dataset store.  
The same `DatasetId` and `Version` were registered with different cases. Bump the dataset version or fix the accidental drift.

Pass rate is `0.0` for a metric you expected.  
Check the metric name. `PassRate(...)` uses metric display names such as `Output Contains`, `Equals Ground Truth`, and `Tool Was Called`, not necessarily the evaluator class name.

Infrastructure errors show up in the report.  
Batch separates infrastructure failures from task failures. `InfrastructureErrorRate` reflects exhausted infrastructure errors such as rate limits; treat high infrastructure error rates as flaky eval environment signals and rerun before making product decisions.
