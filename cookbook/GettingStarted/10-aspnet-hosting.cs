#:sdk Microsoft.NET.Sdk.Web
#:package HPD-Agent.AspNetCore@0.9.5
#:package HPD-Agent.Providers.OpenAI@0.9.5
#:property TargetFramework=net10.0

// This sample hosts an HPD Agent as an ASP.NET Core API.

using HPD.Agent;
using HPD.Agent.AspNetCore;
using HPD.Agent.Providers.OpenAI;

var builder = WebApplication.CreateBuilder(args);

// Keep server state next to the sample so sessions and stored agent
// definitions survive app restarts but remain easy to delete.
var dataRoot = Path.Combine(Directory.GetCurrentDirectory(), ".hpd-hosting");

// Register one named hosted agent. The AgentConfig is the default agent; the
// recipe is the same AgentBuilder chain a console app uses. Hosting applies it
// once to build the runtime when the app starts. The name selects this hosted
// agent when routes call MapHPDAgent("cookbook-agent").
builder.Services.AddHPDAgent(
    "cookbook-agent",
    new AgentConfig
    {
        Name = "Cookbook Agent",
        SystemInstructions = "You are a hosted HPD Agent. Be concise and helpful.",
    },
    agent => agent
        .WithOpenAI("gpt-5-mini")
        // Stores live in the recipe. The hosted runtime uses them for every
        // session, thread, and stored definition it serves.
        .WithFileSessionStore(Path.Combine(dataRoot, "sessions"))
        .WithAgentStore(new JsonAgentStore(Path.Combine(dataRoot, "agents")), persistOnBuild: false));

var app = builder.Build();

app.MapGet("/", () => "HPD Agent is hosted. Try POST /hpd/sessions or the streaming endpoints.");

var hpd = app.MapGroup("/hpd");
hpd.MapHPDAgentRuntimeApi("cookbook-agent");
hpd.MapHPDAgentAdministrationApi("cookbook-agent");

app.Run();
