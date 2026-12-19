using System.Text.Json;
using System.Threading.Channels;
using HPD.Agent;
using HPD.Agent.Voice;

namespace HPD.Agent.VoiceCallDemo;

/// <summary>
/// Sends the page what happens on calls, as server-sent events: one stream for the one person testing. Each line is
/// JSON with a <c>kind</c> the page shows in the transcript (<c>caller</c>, <c>agent</c>) or the events log (<c>log</c>).
/// </summary>
public sealed class CallFeed
{
    private readonly List<Channel<string>> _readers = [];

    public void Send(string kind, string text, string? id = null, bool final = true)
    {
        var line = JsonSerializer.Serialize(new FeedLine(kind, text, id, final), FeedJson.Default.FeedLine);
        Console.WriteLine($"[{kind}] {text}");
        lock (_readers)
            foreach (var reader in _readers)
                reader.Writer.TryWrite(line);
    }

    public async Task StreamAsync(HttpContext http)
    {
        http.Response.ContentType = "text/event-stream";
        var reader = Channel.CreateUnbounded<string>();
        lock (_readers)
            _readers.Add(reader);
        try
        {
            await http.Response.WriteAsync(": connected\n\n", http.RequestAborted);
            await http.Response.Body.FlushAsync(http.RequestAborted);
            await foreach (var line in reader.Reader.ReadAllAsync(http.RequestAborted))
            {
                await http.Response.WriteAsync($"data: {line}\n\n", http.RequestAborted);
                await http.Response.Body.FlushAsync(http.RequestAborted);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            lock (_readers)
                _readers.Remove(reader);
        }
    }
}

public sealed record FeedLine(string Kind, string Text, string? Id, bool Final);

[System.Text.Json.Serialization.JsonSourceGenerationOptions(PropertyNamingPolicy = System.Text.Json.Serialization.JsonKnownNamingPolicy.CamelCase)]
[System.Text.Json.Serialization.JsonSerializable(typeof(FeedLine))]
internal sealed partial class FeedJson : System.Text.Json.Serialization.JsonSerializerContext;

/// <summary>
/// Watches each call's session with the runtime's public event subscription, from the call-started hook to a moment
/// after the call-ended hook, and forwards what the page shows. Added before <c>AddVoice</c>, so its start hook runs
/// before the greeting and the greeting's text is seen.
/// </summary>
public sealed class CallObserver(CallFeed feed, DemoSetup setup, IContentStore content) : IVoiceCallMiddleware
{
    private readonly Dictionary<string, IDisposable> _watching = [];

    /// <summary>Set once the hosted runtime has started.</summary>
    public Func<AgentRuntime>? Runtime { get; set; }

    public Task OnCallStartedAsync(CallStartedContext context, CancellationToken cancellationToken)
    {
        var agent = setup.Find(context.AgentId);
        var session = context.Channel.Scope.SessionId;
        feed.Send("call", "started", context.CallId);
        feed.Send("log",
            $"call started: agent {context.AgentId} (combo {agent?.Combo}, source {agent?.Source}), hosting {setup.Hosting}, " +
            $"caller {context.Caller.Id}, session {session}, first call {context.IsFirstCall}");
        feed.Send("log",
            $"overrides: agent client {agent?.Overrides ?? "none"}; runtime-wide none (no public API); run config none (calls take none)");
        lock (_watching)
            _watching[context.CallId] = Watch(session);
        return Task.CompletedTask;
    }

    public async Task OnCallEndedAsync(CallEndedContext context, CancellationToken cancellationToken)
    {
        // The page closes its connection only for its own call: the feed carries every call's events.
        feed.Send("call", "ended", context.CallId);
        // The end events are published before this hook; give the subscription a moment to deliver them.
        await Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None);
        lock (_watching)
            if (_watching.Remove(context.CallId, out var watch))
                watch.Dispose();
    }

    /// <summary>Forwards the events of every thread of <paramref name="sessionId"/> until disposed.</summary>
    public IDisposable Watch(string sessionId) =>
        Runtime!().Subscribe<AgentEvent>(sessionId, evt => OnEventAsync(sessionId, evt));

    // One line per caller turn: times from the end of the caller's speech (D20 (f)).
    // The provider's own reason: code, HTTP status, message, and the request id to quote to the provider's support.
    private static string Describe(HPD.Agent.ErrorHandling.ProviderErrorInfo e) =>
        $"{e.Code}{(e.StatusCode is { } status ? $" (HTTP {status})" : "")}: {e.Message}" +
        $"{(e.Category is not HPD.Agent.ErrorHandling.ErrorCategory.Unknown ? $" [{e.Category}]" : "")}" +
        $"{(e.RequestId is { } id ? $" request {id}" : "")}";

    private static string LatencyLine(CallTurnLatencyEvent e)
    {
        static string Ms(TimeSpan? t) => t is { } v ? $"{v.TotalMilliseconds:F0} ms" : "-";
        var commits = e.TranscriptCommits.Count == 0 ? "-" : string.Join(", ", e.TranscriptCommits.Select(c => Ms(c)));
        return $"turn latency: commits {commits}; end of turn {Ms(e.EndOfTurn)}; preemptive {e.Preemptive} ({e.PreemptiveAttempts}); " +
               $"reply {Ms(e.ReplyStarted)}; first text {Ms(e.FirstText)}; first piece {Ms(e.FirstPiece)}; first audio {Ms(e.FirstAudio)}";
    }

    private async ValueTask OnEventAsync(string sessionId, AgentEvent evt)
    {
        switch (evt)
        {
            case UserAudioTranscriptDeltaEvent e: feed.Send("caller", e.Text, e.MessageId, final: false); break;
            case UserAudioTranscriptCompletedEvent e: feed.Send("caller", e.Text, e.MessageId); break;
            case UserAudioTranscriptFailedEvent e: feed.Send("log", $"transcript failed: {(e.Error is { } error ? Describe(error) : e.ErrorMessage)}"); break;
            case UserMessageEvent e when !string.IsNullOrWhiteSpace(e.Text): feed.Send("caller", e.Text, e.MessageId); break;
            // The agent's line is the text spoken so far (VoiceSettings.Output.TranscriptTiming): each update replaces it.
            case SpeechOutputProgressEvent e: feed.Send("agent", e.Text, e.MessageId, final: false); break;
            case ThreadMessageReplacedEvent e: feed.Send("agent-replaced", e.Replacement.Text, e.MessageId); feed.Send("log", $"agent message stored as heard ({e.Reason}): \"{e.Replacement.Text}\""); break;
            case CallerSpeechStartedEvent: feed.Send("log", "caller speech started"); break;
            case CallerSpeechEndedEvent e: feed.Send("log", $"caller speech ended ({e.Duration.TotalMilliseconds:F0} ms)"); break;
            case SpeechOutputStartedEvent: feed.Send("log", "agent speaking"); break;
            case SpeechOutputPausedEvent e: feed.Send("log", $"barge-in: agent paused at {e.Played.TotalSeconds:F1} s"); break;
            case SpeechOutputResumedEvent e: feed.Send("log", $"false interruption: agent resumed from {e.Played.TotalSeconds:F1} s"); break;
            case SpeechOutputInterruptedEvent e:
                if (e.HeardText.Length > 0)
                    feed.Send("agent", e.HeardText, e.MessageId); // the line ends where the caller stopped hearing it
                feed.Send("log", $"barge-in: agent cut at {e.Played.TotalSeconds:F1} s; caller heard \"{e.HeardText}\"");
                break;
            case SpeechOutputCompletedEvent: feed.Send("log", "agent finished speaking"); break;
            case SpeechOutputFailedEvent e: feed.Send("log", $"speech failed: {Describe(e.Error)}"); break;
            case CallFailedEvent e: feed.Send("log", $"call failed{(e.Family is { } family ? $" ({family})" : "")}: {Describe(e.Error)}"); break;
            case ToolCallStartEvent e: feed.Send("log", $"tool call: {e.Name}"); break;
            case PermissionRequestEvent e: feed.Send("log", $"approval asked: {e.FunctionName ?? e.SourceName}"); break;
            case PermissionResolvedEvent e: feed.Send("log", $"approval resolved: {e.DecisionKind} ({e.ChoiceId ?? "no choice"}, by {e.DecisionSource})"); break;
            // A cancelled turn ends with MessageTurnErrorEvent too, carrying its cancellation: on a call that is a turn
            // a newer caller turn superseded, or barge-in, not a failure.
            case MessageTurnErrorEvent { Cancellation: { } c }: feed.Send("log", $"turn interrupted ({c.Reason ?? c.Cause.ToString()})"); break;
            case MessageTurnErrorEvent e: feed.Send("log", $"turn failed: {e.ErrorMessage}"); break;
            case CallStartedEvent e: feed.Send("log", $"CallStartedEvent {e.CallId}"); break;
            case CallTurnLatencyEvent e: feed.Send("log", LatencyLine(e)); break;
            case CallEndedEvent e:
                feed.Send("log", $"call ended: {e.Reason}, {e.Duration.TotalSeconds:F0} s, caller turns {e.CallerTurns}, agent turns {e.AgentTurns}, interruptions {e.Interruptions}, agents {string.Join(", ", e.Agents)}");
                break;
            case CallRecordingCapturedEvent e:
                await SaveAsync(sessionId, e.ContentId, $"call-{e.CallId}.wav", $"call recording ({e.Duration.TotalSeconds:F0} s, {string.Join("/", e.Channels)})");
                break;
            case SpeechOutputArtifactCapturedEvent e:
                await SaveAsync(sessionId, e.ContentId, $"reply-{e.MessageId}.{(e.MediaType == "audio/mpeg" ? "mp3" : "wav")}", $"spoken reply ({e.MediaType})");
                break;
        }
    }

    // The artifact is in the session's content store; a copy goes to recordings/ to listen to.
    private async Task SaveAsync(string sessionId, string contentId, string fileName, string what)
    {
        var bytes = await content.ReadBytesAsync(new ContentAddress(ContentScope.Create(sessionId), contentId));
        var path = Path.GetFullPath(Path.Combine("recordings", fileName));
        if (bytes is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes);
        }
        feed.Send("log", $"{what} stored in the content store: session {sessionId}, content {contentId}" +
            (bytes is null ? " (could not be read back)" : $"; copy at {path}"));
    }
}
