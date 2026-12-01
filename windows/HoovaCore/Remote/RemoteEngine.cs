using System.Buffers;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Hoova.Core;

/// <summary>
/// Explains with an external model (RemoteExplainer.swift): nothing to download or keep in memory, but the term, the
/// passage and the title go to the provider. The instructions, the prompt, the language and the options are the local
/// model's; the requests are those the Mac sends. The key comes from the app and is never written anywhere.
/// </summary>
public sealed class RemoteEngine : IEngine
{
    private static readonly TimeSpan WarmUpInterval = TimeSpan.FromSeconds(20);
    private readonly Provider provider;
    private readonly string model;
    private readonly string apiKey;
    private readonly ExplanationLanguage language;
    /// <summary>Every request goes through this client: the connection opened at the first Ctrl serves the second.</summary>
    private readonly HttpClient http;
    private readonly bool ownsClient;
    private long lastWarmUp = long.MinValue;

    /// <param name="budget">The text around the passage, in characters: 12,000, as on the Mac.</param>
    public RemoteEngine(Provider provider, string? model, string apiKey, ExplanationLanguage language, HttpClient? http = null, int budget = 12_000)
    {
        this.provider = provider;
        this.model = string.IsNullOrWhiteSpace(model) ? provider.DefaultModel() : model;
        this.apiKey = apiKey;
        this.language = language;
        ownsClient = http is null;
        this.http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        ContextBudget = budget;
    }

    public string ModelName => $"{model} ({provider.Name()})";
    public int ContextBudget { get; }

    /// <summary>Nothing to load: the engine is ready at once.</summary>
    public event Action<bool>? LoadedChanged
    {
        add => value?.Invoke(true);
        remove { }
    }

    /// <summary>
    /// Opens the connection to the provider ahead of time, at most every 20 s: at the second Ctrl, the request leaves
    /// without waiting for the connection and its encryption. Nothing is sent, neither the text nor the key: a HEAD
    /// request to the provider's address, whose answer is ignored.
    /// </summary>
    public Task PrepareAsync(CancellationToken cancellationToken = default)
    {
        if (provider.IsLocal()) return Task.CompletedTask;
        var now = Stopwatch.GetTimestamp();
        var last = Interlocked.Read(ref lastWarmUp);
        if (last != long.MinValue && Stopwatch.GetElapsedTime(last, now) < WarmUpInterval) return Task.CompletedTask;
        if (Interlocked.CompareExchange(ref lastWarmUp, now, last) != last) return Task.CompletedTask;
        _ = Task.Run(async () =>
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Head, provider.Address());
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                // Only a head start: the explanation will connect itself.
            }
        }, CancellationToken.None);
        return Task.CompletedTask;
    }

    public Task PrepareAsync(Capture capture, CancellationToken cancellationToken = default) => PrepareAsync(cancellationToken);

    public Task UnloadAsync() => Task.CompletedTask;

    public ValueTask DisposeAsync()
    {
        if (ownsClient) http.Dispose();
        return ValueTask.CompletedTask;
    }

    public async IAsyncEnumerable<Explanation> ExplainAsync(
        Capture capture, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var grounding = Grounding.Find(capture);
        var prompt = Prompts.Prompt(capture, grounding, language.Code(capture), ContextBudget, language.Passage(capture));
        var raw = new StringBuilder();
        await foreach (var piece in StreamAsync(Prompts.Instructions, prompt, maxTokens: 110, temperature: true, cancellationToken))
        {
            raw.Append(piece);
            var (text, uncertain) = Prompts.Split(raw.ToString());
            yield return new Explanation(text, ExplanationSource.Model, uncertain, IsFinal: false);
        }
        var (final, unsure) = Prompts.Split(raw.ToString());
        yield return new Explanation(final, grounding.SourceOf(final, capture.Term), unsure, IsFinal: true);
    }

    /// <summary>Checks the key and the model with a tiny request, before keeping them.</summary>
    public async Task CheckAsync(CancellationToken cancellationToken = default)
    {
        await foreach (var _ in StreamAsync(null, "Reply with: OK", maxTokens: 16, temperature: false, cancellationToken)) { }
    }

    /// <summary>The pieces of the answer as the provider writes them.</summary>
    private async IAsyncEnumerable<string> StreamAsync(
        string? instructions, string prompt, int maxTokens, bool temperature, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var request = Request(instructions, prompt, maxTokens, temperature);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException e)
        {
            throw Unreachable(e);
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode) throw Refused((int)response.StatusCode);
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken), Encoding.UTF8);
            while (await ReadLineAsync(reader, cancellationToken) is { } line)
            {
                var data = provider == Provider.Ollama ? line : line.StartsWith("data:", StringComparison.Ordinal) ? line[5..].TrimStart() : null;
                if (string.IsNullOrEmpty(data)) continue;
                if (data == "[DONE]") break;
                var (piece, done) = Parse(data);
                if (piece.Length > 0) yield return piece;
                if (done) break;
            }
        }
    }

    private HttpRequestMessage Request(string? instructions, string prompt, int maxTokens, bool temperature)
    {
        var body = new ArrayBufferWriter<byte>();
        Uri url;
        using (var json = new Utf8JsonWriter(body))
        {
            json.WriteStartObject();
            switch (provider)
            {
                case Provider.Anthropic:
                    url = new Uri(provider.Address(), "v1/messages");
                    json.WriteString("model", model);
                    json.WriteNumber("max_tokens", maxTokens);
                    if (instructions is not null) json.WriteString("system", instructions);
                    json.WriteStartArray("messages");
                    Message(json, "user", prompt);
                    json.WriteEndArray();
                    if (temperature) json.WriteNumber("temperature", 0);
                    json.WriteBoolean("stream", true);
                    break;
                case Provider.Gemini:
                    // As the Mac: the instructions, then the prompt, both from the user; no thinking.
                    url = new Uri(provider.Address(), $"v1beta/models/{Uri.EscapeDataString(model)}:streamGenerateContent?alt=sse");
                    json.WriteStartArray("contents");
                    foreach (var text in instructions is null ? new[] { prompt } : new[] { instructions, prompt })
                    {
                        json.WriteStartObject();
                        json.WriteString("role", "user");
                        json.WriteStartArray("parts");
                        json.WriteStartObject();
                        json.WriteString("text", text);
                        json.WriteEndObject();
                        json.WriteEndArray();
                        json.WriteEndObject();
                    }
                    json.WriteEndArray();
                    json.WriteStartObject("generationConfig");
                    json.WriteNumber("maxOutputTokens", maxTokens);
                    if (temperature) json.WriteNumber("temperature", 0);
                    json.WriteStartObject("thinkingConfig");
                    json.WriteBoolean("includeThoughts", false);
                    json.WriteEndObject();
                    json.WriteEndObject();
                    break;
                case Provider.Ollama:
                    url = new Uri(provider.Address(), "api/chat");
                    json.WriteString("model", model);
                    Messages(json, instructions, prompt);
                    json.WriteBoolean("stream", true);
                    json.WriteStartObject("options");
                    if (temperature) json.WriteNumber("temperature", 0);
                    json.WriteNumber("num_predict", maxTokens);
                    json.WriteEndObject();
                    break;
                default:
                    // OpenAI's Chat Completions, which Mistral speaks too. OpenAI's recent models refuse a fixed temperature.
                    url = new Uri(provider.Address(), "chat/completions");
                    json.WriteString("model", model);
                    Messages(json, instructions, prompt);
                    json.WriteBoolean("stream", true);
                    if (provider == Provider.OpenAI)
                    {
                        json.WriteNumber("max_completion_tokens", maxTokens);
                    }
                    else
                    {
                        json.WriteNumber("max_tokens", maxTokens);
                        if (temperature) json.WriteNumber("temperature", 0);
                    }
                    break;
            }
            json.WriteEndObject();
        }
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(body.WrittenSpan.ToArray()) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        switch (provider)
        {
            case Provider.Anthropic:
                request.Headers.Add("x-api-key", apiKey);
                request.Headers.Add("anthropic-version", "2023-06-01");
                break;
            case Provider.Gemini:
                request.Headers.Add("x-goog-api-key", apiKey);
                break;
            case Provider.Ollama:
                break;
            default:
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                break;
        }
        return request;
    }

    private static void Messages(Utf8JsonWriter json, string? instructions, string prompt)
    {
        json.WriteStartArray("messages");
        if (instructions is not null) Message(json, "system", instructions);
        Message(json, "user", prompt);
        json.WriteEndArray();
    }

    private static void Message(Utf8JsonWriter json, string role, string content)
    {
        json.WriteStartObject();
        json.WriteString("role", role);
        json.WriteString("content", content);
        json.WriteEndObject();
    }

    /// <summary>One event of the stream: the new text, and whether the answer is complete.</summary>
    private (string Piece, bool Done) Parse(string data)
    {
        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return ("", false);
        if (root.TryGetProperty("error", out _)) throw new EngineException(EngineError.ProviderUnavailable, $"{provider.Name()} ne répond pas pour l'instant.");
        switch (provider)
        {
            case Provider.Anthropic:
                var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
                if (type == "message_stop") return ("", true);
                return type == "content_block_delta" && root.TryGetProperty("delta", out var delta)
                    && delta.TryGetProperty("type", out var deltaType) && deltaType.GetString() == "text_delta"
                    && delta.TryGetProperty("text", out var text) ? (text.GetString() ?? "", false) : ("", false);
            case Provider.Gemini:
                var pieces = new StringBuilder();
                var finished = false;
                if (root.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
                {
                    var candidate = candidates[0];
                    finished = candidate.TryGetProperty("finishReason", out _);
                    if (candidate.TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
                    {
                        foreach (var part in parts.EnumerateArray())
                        {
                            if (part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True) continue;
                            if (part.TryGetProperty("text", out var partText)) pieces.Append(partText.GetString());
                        }
                    }
                }
                return (pieces.ToString(), finished);
            case Provider.Ollama:
                var said = root.TryGetProperty("message", out var message) && message.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";
                return (said, root.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True);
            default:
                if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0) return ("", false);
                var choice = choices[0];
                var written = choice.TryGetProperty("delta", out var d) && d.TryGetProperty("content", out var dc) && dc.ValueKind == JsonValueKind.String
                    ? dc.GetString() ?? "" : "";
                return (written, false);
        }
    }

    private async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        try
        {
            return await reader.ReadLineAsync(cancellationToken);
        }
        catch (Exception e) when (e is IOException or HttpRequestException && !cancellationToken.IsCancellationRequested)
        {
            throw Unreachable(e);
        }
    }

    /// <summary>A clear sentence instead of the technical error: the card shows it (RemoteExplainer.readable).</summary>
    private EngineException Unreachable(Exception e) => provider.IsLocal()
        ? new EngineException(EngineError.Offline, "Ollama ne répond pas : ouvre-le sur ce PC, puis réessaie.", e)
        : new EngineException(EngineError.Offline, $"Pas de connexion à Internet : {provider.Name()} est injoignable.", e);

    private EngineException Refused(int status)
    {
        var name = provider.Name();
        return status switch
        {
            401 or 403 => new EngineException(EngineError.KeyRefused, $"{name} refuse la clé API."),
            402 => new EngineException(EngineError.CreditExhausted, $"Le crédit est épuisé chez {name}."),
            404 => new EngineException(EngineError.ModelNotFound, $"Le modèle « {model} » n'existe pas chez {name}."),
            429 => new EngineException(EngineError.RateLimited, $"{name} refuse pour l'instant : trop de demandes, ou crédit épuisé."),
            >= 500 and <= 599 => new EngineException(EngineError.ProviderUnavailable, $"{name} ne répond pas pour l'instant."),
            _ => new EngineException(EngineError.ProviderError, $"{name} a renvoyé une erreur ({status})."),
        };
    }
}
