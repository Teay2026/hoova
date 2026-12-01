using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Hoova.Core;

/// <summary>
/// Explains with a local model run by llama-server, started on demand (Explainer.swift on the Mac). llama-server keeps the
/// longest common start of the prompts in its cache: the instructions are read once, and a term's prompt read beforehand
/// leaves the model only to write.
/// </summary>
public sealed class LlamaServerEngine : IEngine
{
    private readonly LlamaServerOptions options;
    private readonly ExplanationLanguage language;
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(2) })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };
    private readonly SemaphoreSlim starting = new(1, 1);
    private readonly KillOnCloseJob? job = OperatingSystem.IsWindows() ? new KillOnCloseJob() : null;
    private readonly Dictionary<AnswerKey, Explanation> answers = [];
    private LlamaServerProcess? server;
    private string? prepared;
    /// <summary>The last use of the model, and the uses going on: the idle watch unloads it only when both allow.</summary>
    private long lastUse = System.Diagnostics.Stopwatch.GetTimestamp();
    private int active;
    private CancellationTokenSource? idleWatch;

    public LlamaServerEngine(LlamaServerOptions options, ExplanationLanguage language)
    {
        this.options = options;
        this.language = language;
    }

    public string ModelName => options.ModelName;
    public int ContextBudget => options.ContextBudget;
    public event Action<bool>? LoadedChanged;

    public async Task PrepareAsync(CancellationToken cancellationToken = default)
    {
        using var use = Use();
        await ServerAsync(cancellationToken);
    }

    public async Task PrepareAsync(Capture capture, CancellationToken cancellationToken = default)
    {
        using var use = Use();
        var running = await ServerAsync(cancellationToken);
        var text = GemmaFormat.Text(Prompts.Instructions, Prompt(capture, language.Code(capture)));
        if (text == prepared) return;
        // With nothing to write, llama-server only reads the prompt into its cache.
        using var response = await SendAsync(running, text, maxTokens: 0, stream: false, cancellationToken);
        prepared = text;
    }

    public async IAsyncEnumerable<Explanation> ExplainAsync(
        Capture capture, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var answerLanguage = language.Code(capture);
        var key = new AnswerKey(answerLanguage, capture.Term.ToLowerInvariant(), capture.Context, capture.Beginning, capture.Before, capture.After);
        if (options.CachesAnswers && Remembered(key) is { } remembered)
        {
            yield return remembered;
            yield break;
        }
        using var use = Use();
        var running = await ServerAsync(cancellationToken);
        var grounding = Grounding.Find(capture);
        var text = GemmaFormat.Text(Prompts.Instructions, Prompt(capture, answerLanguage, grounding));
        var wasPrepared = text == prepared;
        prepared = null;

        using var response = await SendAsync(running, text, options.MaxTokens, stream: true, cancellationToken);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken), Encoding.UTF8);
        var raw = new StringBuilder();
        GenerationStats? stats = null;
        while (await ReadLineAsync(reader, cancellationToken) is { } line)
        {
            if (!line.StartsWith("data: ", StringComparison.Ordinal)) continue;
            var (content, done, chunkStats) = Parse(line.AsMemory(6));
            if (content.Length > 0)
            {
                raw.Append(content);
                var (partial, unsure) = Prompts.Split(raw.ToString());
                yield return new Explanation(partial, ExplanationSource.Model, unsure, IsFinal: false);
            }
            stats ??= chunkStats;
            if (done) break;
        }
        cancellationToken.ThrowIfCancellationRequested();
        var (final, uncertain) = Prompts.Split(raw.ToString());
        var explanation = new Explanation(final, grounding.SourceOf(final, capture.Term), uncertain, IsFinal: true)
        {
            Stats = stats,
            WasPrepared = wasPrepared,
        };
        if (options.CachesAnswers) lock (answers) answers[key] = explanation with { FromMemory = true, Stats = null };
        yield return explanation;
    }

    public async Task UnloadAsync()
    {
        await starting.WaitAsync();
        try
        {
            await StopAsync();
        }
        finally
        {
            starting.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await UnloadAsync();
        http.Dispose();
        if (OperatingSystem.IsWindows()) job?.Dispose();
        starting.Dispose();
    }

    private string Prompt(Capture capture, string answerLanguage, Grounding? grounding = null) =>
        Prompts.Prompt(capture, grounding ?? Grounding.Find(capture), answerLanguage, ContextBudget, language.Passage(capture));

    private Explanation? Remembered(AnswerKey key)
    {
        lock (answers) return answers.TryGetValue(key, out var found) ? found : null;
    }

    /// <summary>The running server, started if needed; a server that stopped is started again.</summary>
    private async Task<LlamaServerProcess> ServerAsync(CancellationToken cancellationToken)
    {
        await starting.WaitAsync(cancellationToken);
        try
        {
            if (server is { HasExited: false } running) return running;
            if (server is not null) await StopAsync();
            var started = await LlamaServerProcess.StartAsync(options, job, http, cancellationToken);
            server = started;
            if (options.IdleTimeout is { } timeout)
            {
                idleWatch = new CancellationTokenSource();
                _ = WatchIdleAsync(timeout, idleWatch.Token);
            }
            LoadedChanged?.Invoke(true);
            // The instructions read once, before any term: every prompt starts with them. Read back from the disk when
            // they were kept there, otherwise read by the model, then kept.
            var kept = CacheFile();
            if (kept is null || !await SlotAsync(started, "restore", kept, cancellationToken))
            {
                using (await SendAsync(started, GemmaFormat.Text(Prompts.Instructions, Prompts.Probe("")), 0, false, cancellationToken)) { }
                if (kept is not null) await SlotAsync(started, "save", kept, cancellationToken);
            }
            return started;
        }
        finally
        {
            starting.Release();
        }
    }

    private async Task StopAsync()
    {
        if (server is null) return;
        var stopped = server;
        server = null;
        prepared = null;
        idleWatch?.Cancel();
        idleWatch?.Dispose();
        idleWatch = null;
        await stopped.DisposeAsync();
        LoadedChanged?.Invoke(false);
    }

    /// <summary>Marks a use of the model, from now until it is disposed.</summary>
    private UseScope Use()
    {
        Interlocked.Increment(ref active);
        Interlocked.Exchange(ref lastUse, System.Diagnostics.Stopwatch.GetTimestamp());
        return new UseScope(this);
    }

    private readonly struct UseScope(LlamaServerEngine engine) : IDisposable
    {
        public void Dispose()
        {
            Interlocked.Exchange(ref engine.lastUse, System.Diagnostics.Stopwatch.GetTimestamp());
            Interlocked.Decrement(ref engine.active);
        }
    }

    /// <summary>Unloads the model when it has not served for the timeout: Hoova then keeps almost nothing in memory.</summary>
    private async Task WatchIdleAsync(TimeSpan timeout, CancellationToken token)
    {
        try
        {
            while (true)
            {
                var wait = timeout - System.Diagnostics.Stopwatch.GetElapsedTime(Interlocked.Read(ref lastUse));
                if (Volatile.Read(ref active) > 0) wait = timeout;
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, token);
                    continue;
                }
                await UnloadAsync();
                return;
            }
        }
        catch (OperationCanceledException)
        {
            // Unloaded or disposed meanwhile.
        }
    }

    /// <summary>
    /// The name of the instructions' cache: it depends on the model and the exact instructions, so that a change of
    /// either reads them again.
    /// </summary>
    private string? CacheFile()
    {
        if (options.CacheFolder is null) return null;
        var model = new FileInfo(options.ModelPath);
        var key = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"{model.Name}|{model.Length}|{Prompts.Instructions}"));
        return $"instructions-{Convert.ToHexStringLower(key)[..16]}.bin";
    }

    /// <summary>Saves or restores the slot's cache in the cache folder; false when llama-server cannot.</summary>
    private async Task<bool> SlotAsync(LlamaServerProcess running, string action, string file, CancellationToken cancellationToken)
    {
        var body = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(body))
        {
            json.WriteStartObject();
            json.WriteString("filename", file);
            json.WriteEndObject();
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(running.Address, $"slots/0?action={action}"))
        {
            Content = new ByteArrayContent(body.WrittenSpan.ToArray()),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", running.Key);
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        LlamaServerProcess running, string text, int maxTokens, bool stream, CancellationToken cancellationToken)
    {
        var body = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(body))
        {
            json.WriteStartObject();
            json.WriteString("prompt", text);
            json.WriteNumber("n_predict", maxTokens);
            json.WriteNumber("temperature", 0);
            json.WriteBoolean("cache_prompt", true);
            json.WriteBoolean("stream", stream);
            json.WriteEndObject();
        }
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(running.Address, "completion"))
        {
            Content = new ByteArrayContent(body.WrittenSpan.ToArray()),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", running.Key);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException e)
        {
            throw new EngineException(EngineError.RequestFailed, "llama-server did not answer.", e);
        }
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var status = (int)response.StatusCode;
            response.Dispose();
            throw new EngineException(EngineError.RequestFailed, $"llama-server refused the request ({status}).");
        }
        return response;
    }

    private static async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        try
        {
            return await reader.ReadLineAsync(cancellationToken);
        }
        catch (Exception e) when (e is IOException or HttpRequestException && !cancellationToken.IsCancellationRequested)
        {
            throw new EngineException(EngineError.RequestFailed, "llama-server stopped while answering.", e);
        }
    }

    /// <summary>One event of the stream: the new text, whether it is the last one, and on the last one, the timings.</summary>
    private static (string Content, bool Done, GenerationStats? Stats) Parse(ReadOnlyMemory<char> data)
    {
        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;
        if (root.TryGetProperty("error", out var error))
        {
            var message = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var m) ? m.GetString() : null;
            throw new EngineException(EngineError.RequestFailed, $"llama-server failed: {message}");
        }
        var content = root.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";
        var done = root.TryGetProperty("stop", out var stop) && stop.ValueKind == JsonValueKind.True;
        GenerationStats? stats = null;
        if (done && root.TryGetProperty("timings", out var timings))
        {
            static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out var i) ? i : 0;
            static double Double(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetDouble(out var d) ? d : 0;
            stats = new GenerationStats(
                PromptTokens: Int(root, "tokens_evaluated"), CachedTokens: Int(timings, "cache_n"), ReadTokens: Int(timings, "prompt_n"),
                GeneratedTokens: Int(timings, "predicted_n"), ReadTime: TimeSpan.FromMilliseconds(Double(timings, "prompt_ms")),
                WriteTime: TimeSpan.FromMilliseconds(Double(timings, "predicted_ms")));
        }
        return (content, done, stats);
    }

    /// <summary>What makes two explanations the same: the language, the term, and everything read around it.</summary>
    private readonly record struct AnswerKey(string Language, string Term, string Context, string? Beginning, string? Before, string? After);
}
