// Voice call demo: call an HPD agent from Chrome and watch the call. See README.md.
//
//   dotnet run                      ASP.NET hosting: AddVoiceCalls + MapVoiceCalls (default)
//   dotnet run -- --hosting runtime runtime-owned route: AddVoice + AddWebRtcCalls, signalling to runtime.WebRtcCalls
//   dotnet run -- --hosting own     the app's own AudioCallHost, whose handler is runtime.AnswerCallAsync
//
// Open http://localhost:5230/ in Chrome, pick an agent, click Call.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using HPD.Agent;
using HPD.Agent.AspNetCore;
using HPD.Agent.Channels;
using HPD.Agent.Hosting.Lifecycle;
using HPD.Agent.Providers;
using HPD.Agent.Voice;
using HPD.Agent.Voice.AspNetCore;
using HPD.Agent.VoiceCallDemo;
using HPD.Audio.Calls;
using HPD.Audio.WebRTC;
using HPD.RealtimeMedia;
using HPD.RealtimeMedia.AspNetCore;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // agents/ and wwwroot/ are copied next to the build; data goes to the folder you run from.
    ContentRootPath = AppContext.BaseDirectory
});
builder.WebHost.UseUrls("http://localhost:5230");
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);

var hosting = builder.Configuration["hosting"] ?? "aspnet";
if (hosting is not ("aspnet" or "runtime" or "own"))
{
    Console.Error.WriteLine($"--hosting is aspnet, runtime or own, not '{hosting}'.");
    return 1;
}

// The agents' secret references (openai:ApiKey, elevenlabs:ApiKey) resolve from these variables. A .env file in the
// folder you run from fills in the ones the environment does not set. Values are never printed.
string[] keys = ["OPENAI_API_KEY", "ELEVENLABS_API_KEY"];
var fromFile = DotEnv.Load(Path.GetFullPath(".env"));
foreach (var name in keys)
    Console.WriteLine(string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))
        ? $"{name}: missing. Agents that use it fail on the call; the page still loads."
        : $"{name}: found in {(fromFile.Contains(name) ? ".env" : "the environment")}.");
var missing = keys.Where(name => string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))).ToArray();

var data = Path.GetFullPath("App_Data");
var feed = new CallFeed();
var setup = new DemoSetup(hosting, missing);
var content = new LocalFileContentStore(Path.Combine(data, "content"));
var observer = new CallObserver(feed, setup, content);
await using var textToSpeech = new TextToSpeechOverrides();

builder.Services.AddHpdGeneratedProviders();
builder.Services.AddHPDAgentRuntime((services, runtime) =>
{
    setup.Agents = DemoAgents.Build(
        Path.Combine(AppContext.BaseDirectory, "agents"), services.GetRequiredService<ProviderComposition>(), textToSpeech);
    runtime
        .WithFileSessionStore(Path.Combine(data, "sessions"))
        .WithContentStore(content)
        .WithPermissions()
        // JSON definitions name BookingTools by its harness identity; this makes the app's own harnesses nameable.
        .WithToolHarnessCatalogFrom<BookingTools>()
        // Only the default-transport agent sets no transport; every other agent sets its own.
        .WithDefaultTransport(AgentModelTransportMode.Realtime)
        // Before AddVoice, so its call-started hook runs before the greeting's.
        .WithMiddleware(observer);
    for (var i = 0; i < setup.Agents.Count; i++)
        runtime.AddAgent(setup.Agents[i].Id, setup.Agents[i].Config, isDefault: i == 0);
    // The page's choice travels in the caller's identity; the route reads it once, when the call opens (D19).
    runtime.AddVoice(voice => voice.Route = context =>
        ValueTask.FromResult<ChannelBinding>(new ChannelBinding.Agent(setup.AgentOf(context.Key.Value))));
    if (hosting == "runtime")
        runtime.AddWebRtcCalls(RealtimeMediaDefaults.WebRtc);
});

if (hosting == "aspnet")
    builder.Services.AddVoiceCalls().AddWebRtc(webrtc => webrtc with { IdentifyCaller = setup.IdentifyCaller });

var app = builder.Build();
AgentRuntime Runtime() => app.Services.GetRequiredService<HPDAgentHost>().Runtime;
observer.Runtime = Runtime;

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/config", () => Results.Json(setup.Describe()));
app.MapGet("/events", feed.StreamAsync);
app.MapPost("/read-aloud", async (HttpContext http) =>
{
    // Run-config override where it applies: a text run on the selected agent, with Voice.ReadAloud = Always.
    var agent = setup.AgentOf(http.Request.Query["agent"].ToString() + "~read-aloud");
    var text = await new StreamReader(http.Request.Body).ReadToEndAsync();
    var runtime = Runtime();
    var chat = await runtime.CreateSessionAsync();
    var session = chat.SessionId;
    using var watch = observer.Watch(session);
    feed.Send("log", $"read-aloud run: agent {agent}, run config Voice.ReadAloud = Always, session {session}");
    try
    {
        var result = await chat.RunAsync(string.IsNullOrWhiteSpace(text) ? "Say hello." : text, agent,
            new AgentRunConfig { Voice = new VoiceConfigOverrides { ReadAloud = ReadAloudMode.Always } });
        feed.Send("agent", result.Text, "read-aloud-" + session);
        await Task.Delay(TimeSpan.FromSeconds(1));
        await http.Response.WriteAsync(result.Text);
    }
    catch (Exception exception)
    {
        feed.Send("log", $"read-aloud run failed: {exception.Message}");
        http.Response.StatusCode = 502;
    }
});

await using var ownHost = hosting == "own" ? new AudioCallHost((call, ct) => Runtime().AnswerCallAsync(call, ct)) : null;
await using var ownRoute = ownHost is null ? null : new WebRtcAudioCallEndpoint(ownHost, RealtimeMediaDefaults.WebRtc);
switch (hosting)
{
    case "aspnet":
        app.MapVoiceCalls(); // POST, PATCH and DELETE /offer
        break;
    default:
        // The runtime's own route, or the app's: the same signalling, written here.
        Signalling.Map(app, () => ownRoute ?? Runtime().WebRtcCalls, setup.IdentifyCaller);
        break;
}

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.WriteLine($"Hosting: {hosting}. {setup.Agents.Count} agents. Open http://localhost:5230/ in Chrome.");
    Console.WriteLine($"Sessions and content: {data}; recording copies: {Path.GetFullPath("recordings")}");
});
await app.RunAsync();
return 0;

/// <summary>The agents, the hosting style, and how a call's caller identity carries the page's choice.</summary>
public sealed class DemoSetup(string hosting, string[] missingKeys)
{
    public string Hosting { get; } = hosting;

    public List<DemoAgent> Agents { get; set; } = [];

    public DemoAgent? Find(string? id) => Agents.FirstOrDefault(agent => agent.Id == id);

    /// <summary>The caller is <c>{agent}~{browser}</c>: one conversation per agent and browser.</summary>
    public AudioCallParty IdentifyCaller(HttpContext http) => new()
    {
        UserId = $"{http.Request.Query["agent"]}~{http.Request.Query["browser"]}",
        DisplayName = "browser"
    };

    public string AgentOf(string caller)
    {
        var id = caller.Split('~')[0];
        return Find(id)?.Id ?? Agents[0].Id;
    }

    public object Describe() => new
    {
        hosting = Hosting,
        missingKeys,
        agents = Agents.Select(agent => new { agent.Id, agent.Combo, agent.Source, agent.Overrides })
    };
}

/// <summary>WebRTC signalling for a route the app holds: what MapVoiceCalls does for the ASP.NET call host.</summary>
internal static class Signalling
{
    public static void Map(WebApplication app, Func<WebRtcAudioCallEndpoint> route, Func<HttpContext, AudioCallParty> identify)
    {
        var json = WebRtcAudioCallJsonContext.Default;
        app.MapPost("/offer", (HttpContext http) => HandleAsync(http, json.WebRtcOfferRequest, async request =>
            Results.Json(await route().HandleOfferAsync(request, identify(http), http.RequestAborted), json.WebRtcOfferResponse)));
        app.MapPatch("/offer", (HttpContext http) => HandleAsync(http, json.WebRtcCandidateRequest, async request =>
        {
            await route().HandleCandidatesAsync(request, http.RequestAborted);
            return Results.NoContent();
        }));
        app.MapDelete("/offer", (HttpContext http) => HandleAsync(http, json.WebRtcHangUpRequest, async request =>
        {
            await route().HandleHangUpAsync(request, http.RequestAborted);
            return Results.NoContent();
        }));
    }

    // A RequestDelegate: runs the operation and writes its result, or the problem body for a refusal.
    private static async Task HandleAsync<T>(HttpContext http, JsonTypeInfo<T> type, Func<T, Task<IResult>> handle)
        where T : class
    {
        IResult result;
        try
        {
            T request;
            try
            {
                request = await http.Request.ReadFromJsonAsync(type, http.RequestAborted)
                    ?? throw new JsonException("The body is null.");
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or BadHttpRequestException)
            {
                throw new AudioCallException(AudioCallFailure.InvalidRequest, "The request body is not valid signaling JSON: " + exception.Message);
            }
            result = await handle(request);
        }
        catch (AudioCallException exception)
        {
            var problem = AudioCallProblem.From(exception);
            result = Results.Json(problem, AudioCallProblemJsonContext.Default.AudioCallProblem, "application/problem+json", problem.Status);
        }
        await result.ExecuteAsync(http);
    }
}

/// <summary>Reads KEY=VALUE lines (# comments, optional quotes) into the process environment, never over a set variable.</summary>
internal static class DotEnv
{
    /// <returns>The names this file set.</returns>
    public static HashSet<string> Load(string path)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (!File.Exists(path))
            return set;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            if (line.StartsWith("export "))
                line = line["export ".Length..].TrimStart();
            var equals = line.IndexOf('=');
            if (equals <= 0)
                continue;
            var name = line[..equals].Trim();
            var value = line[(equals + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0])
                value = value[1..^1];
            if (value.Length == 0 || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)))
                continue;
            Environment.SetEnvironmentVariable(name, value);
            set.Add(name);
        }
        return set;
    }
}
