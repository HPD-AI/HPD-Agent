#:package HPD-Agent.Framework
#:package HPD-Agent.Providers.OpenAI
#:property TargetFramework=net10.0

// This sample registers a ToolHarness: a class that groups related agent capabilities.

using HPD.Agent;
using HPD.Agent.Providers.OpenAI;

// The definition says what the agent is; the runtime runs it.
var assistant = new AgentConfig()
    .WithOpenAI(model: "gpt-5-mini")
    .WithInstructions("You are a support assistant. Use direct order tools for simple order and return questions.")
    .WithToolHarness<SupportToolHarness>();

await using var runtime = await new AgentRuntimeBuilder()
    .AddAgent("support", assistant)
    .BuildAsync();

var result = await runtime.RunAsync("Look up order HPD-1050 and tell me the return policy.");

Console.WriteLine(result.Text);

// Collapsing is enabled automatically. [Collapse] hides these methods behind one
// container tool until the model needs them.
[Collapse(
    "Support tools for looking up orders and return policies.",
    FunctionResult = "Support tools are available. Use the narrowest tool that answers the user.",
    SystemPrompt = "When support tools return data, answer from the tool result instead of guessing."
)]
public class SupportToolHarness
{
    // AIFunction exposes one method as one callable tool.
    [AIFunction(Name = "lookup_order")]
    [AIDescription("Looks up a customer order by order number.")]
    public string LookupOrder([AIDescription("The order number to look up.")] string orderNumber)
    {
        return $"Order {orderNumber} shipped yesterday and is expected to arrive tomorrow.";
    }

    [RequiresPermission]
    [AIFunction(Name = "cancel_order")]
    [AIDescription("Cancels an order. This requires permission before execution.")]
    public string CancelOrder([AIDescription("The order number to cancel.")] string orderNumber)
    {
        return $"Order {orderNumber} was canceled.";
    }

    // Skill groups several tools behind a named workflow the model can activate.
    [Skill]
    public static Skill OrderSupportSkill() => Skill.Create(
        name: "order_support",
        description: "Provides a guided workflow for order lookup and return questions.",
        instructions: SkillInstructions.FromText("""
            Look up the order first. Read the return policy when the customer asks
            about returns. Answer from tool results, and ask for the order number
            when it is missing.
            """),
        capabilities:
        [
            SkillCapabilities.Function<SupportToolHarness>(nameof(LookupOrder)),
            SkillCapabilities.Function<SupportToolHarness>(nameof(GetReturnPolicy))
        ]);

    [AIFunction(Name = "get_return_policy")]
    [AIDescription("Gets the return policy for an order.")]
    public string GetReturnPolicy()
    {
        return "Unopened items can be returned within 30 days.";
    }

    // SubAgent lets the harness delegate a task to another agent.
    [SubAgent]
    public static SubAgent EscalationAgent() => SubAgent.FromConfig(
        "support_escalation",
        "support_escalation",
        "Escalates complex support cases to a specialist agent.",
        new AgentConfig
        {
            Name = "Support Escalation",
            SystemInstructions = "You are a specialist support agent. Resolve complex order and return cases clearly."
        },
        SubAgentContextPolicy.Fresh);
}
