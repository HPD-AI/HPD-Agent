using HPD.Agent;
using HPD.Agent.Providers;
using HPD.Agent.Providers.Audio.ElevenLabs;
using HPD.Agent.Providers.Audio.OpenAI;
using HPD.Agent.Providers.OpenAI;
using HPD.Agent.Serialization;
using Microsoft.Extensions.AI;
using OpenAI.Audio;

namespace HPD.Agent.VoiceCallDemo;

/// <summary>One agent the page can call: a provider combination built from one definition source.</summary>
public sealed record DemoAgent(string Id, string Combo, string Source, string Overrides, AgentConfig Config);

/// <summary>
/// Every agent the page offers, registered up front: an agent is fixed for a call (D19), so each selection on the page
/// is its own agent, and the call's route picks it. Ids are <c>{source}--{combo}</c>.
/// </summary>
public static class DemoAgents
{
    public static readonly string[] Combos =
    [
        "chat-openai-openai", "chat-openai-elevenlabs", "chat-elevenlabs-openai", "chat-elevenlabs-elevenlabs",
        "realtime-openai"
    ];

    // The fluent sources say the same as agents/*.json, in code.
    private const string Instructions =
        "You are Sam, the receptionist at Acme Dental, talking on a phone call. " +
        "Answer in one or two short sentences of plain speech: no lists, no markdown, no emoji. " +
        "You can book appointments with the book_appointment tool; ask for the day and time first. " +
        "If you are interrupted, stop and listen. You have already greeted the caller; never introduce yourself again.";

    public static List<DemoAgent> Build(string agentsDirectory, ProviderComposition providers, TextToSpeechOverrides tts)
    {
        var agents = new List<DemoAgent>();
        foreach (var combo in Combos)
        {
            // (a) JSON only: provider, model and secret reference are data in agents/{combo}.json.
            agents.Add(new(Id("json", combo), combo, "json", "none", Json(agentsDirectory, combo, providers)));

            // (b) C# fluent only.
            agents.Add(new(Id("fluent", combo), combo, "fluent", "none", Fluent(combo, transport: true)));

            // (c) Mixed: the JSON definition plus code on top, a text-to-speech client supplied by the app as the
            // family's Override. Borrowed: one client the app owns, shared. Transferred: the agent's runtime owns it.
            var borrowed = Json(agentsDirectory, combo, providers);
            borrowed = borrowed.WithClientConfig<TextToSpeechClientConfig>(
                ProviderClientFamily.TextToSpeech, family => family with { Override = tts.Borrowed });
            agents.Add(new(Id("mixed-borrowed", combo), combo, "mixed-borrowed", "textToSpeech: Borrowed (code, OpenAI 'alloy')", borrowed));

            var transferred = Json(agentsDirectory, combo, providers);
            transferred = transferred.WithClientConfig<TextToSpeechClientConfig>(
                ProviderClientFamily.TextToSpeech, family => family with { Override = tts.Transfer() });
            agents.Add(new(Id("mixed-transferred", combo), combo, "mixed-transferred", "textToSpeech: Transferred (code, OpenAI 'alloy')", transferred));
        }

        // (d) Transport left unset on the agent: AgentRuntimeBuilder.WithDefaultTransport(Realtime) supplies it.
        agents.Add(new(Id("default-transport", "realtime-openai"), "realtime-openai", "default-transport", "none",
            Fluent("realtime-openai", transport: false)));
        return agents;
    }

    public static string Id(string source, string combo) => $"{source}--{combo}";

    private static AgentConfig Json(string directory, string combo, ProviderComposition providers) =>
        HpdAgentConfigSerializer.ReadFileWithSource(Path.Combine(directory, combo + ".json"), providers)?.Config
        ?? throw new InvalidOperationException($"agents/{combo}.json is empty.");

    private static AgentConfig Fluent(string combo, bool transport)
    {
        var parts = combo.Split('-');
        var config = new AgentConfig { Name = combo, SystemInstructions = Instructions }
            .WithTool<BookingTools>("book_appointment")
            .RequirePermissionFor("book_appointment")
            .WithVoice(voice => voice with
            {
                Greeting = $"Hi, this is Sam at Acme Dental, on the {string.Join(' ', parts)} agent, set up in code. How can I help?",
                // The demo switches agents call after call: greet every call, not only one after a 2-minute gap.
                GreetingRedialWindow = TimeSpan.Zero,
                Recording = voice.Recording with { CallAudio = true }
            });

        // Every builder returns a new definition, so each result is assigned back.
        if (parts[0] == "realtime")
        {
            config = config.WithOpenAIRealtime("gpt-realtime").WithOpenAITextToSpeech("tts-1", voice: "nova");
            return transport ? config.WithTransport(AgentModelTransportMode.Realtime) : config;
        }

        config = config
            .WithOpenAI("gpt-5-mini")
            .WithChatClientConfig(chat => chat with { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low } });
        config = parts[1] == "openai"
            ? config.WithOpenAISpeechToText("gpt-live-transcribe")
            : config.WithElevenLabsSpeechToText(configureOptions: o => o.RealtimeModelId = "scribe_v2_realtime");
        config = parts[2] == "openai"
            ? config.WithOpenAITextToSpeech("tts-1", voice: "nova")
            : config.WithElevenLabsTextToSpeech("eleven_turbo_v2_5", voice: "21m00Tcm4TlvDq8ikWAM");
        return transport ? config.WithTransport(AgentModelTransportMode.Chat) : config;
    }
}

/// <summary>
/// Text-to-speech clients the app builds in code and hands to agents as an Override. Code-built clients have no secret
/// reference, so the app reads OPENAI_API_KEY itself (it never prints it).
/// </summary>
public sealed class TextToSpeechOverrides : IAsyncDisposable
{
    private readonly OpenAITextToSpeechClient _shared = Create();

    /// <summary>One client every mixed-borrowed agent borrows; the app disposes it.</summary>
    public ClientOverride<ITextToSpeechClient> Borrowed =>
        ClientOverride<ITextToSpeechClient>.Borrow(_shared);

    /// <summary>A new client whose ownership passes to the agent's runtime (a transfer is consumed once).</summary>
    public ClientOverride<ITextToSpeechClient> Transfer()
    {
        var client = Create();
        return ClientOverride<ITextToSpeechClient>.Transfer(
            client, new Disposer(client), RuntimeOverrideLifetime.Agent);
    }

    // A distinct voice ("alloy") so an override is audible.
    private static OpenAITextToSpeechClient Create() => new(
        new AudioClient("tts-1", System.Environment.GetEnvironmentVariable("OPENAI_API_KEY") is { Length: > 0 } key ? key : "missing"),
        "tts-1", "alloy", "mp3");

    public ValueTask DisposeAsync()
    {
        _shared.Dispose();
        return ValueTask.CompletedTask;
    }

    private sealed class Disposer(IDisposable client) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            client.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>The agent's one tool. It needs the caller's approval, so a call asks for it aloud.</summary>
public sealed class BookingTools
{
    [AIFunction(Name = "book_appointment")]
    [AIDescription("Books a dental appointment for the caller.")]
    [RequiresPermission(PermissionAuthority = "calendar/book")]
    public string BookAppointment(
        [AIDescription("The day, such as Tuesday or June 3.")] string day,
        [AIDescription("The time, such as 3 pm.")] string time) =>
        $"Booked for {day} at {time}. Confirmation number {Random.Shared.Next(1000, 9999)}.";
}
