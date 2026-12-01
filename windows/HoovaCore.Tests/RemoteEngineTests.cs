using System.Net;
using System.Text;
using Hoova.Core;

namespace HoovaCore.Tests;

/// <summary>
/// The external providers, against a fake server that answers in each provider's own stream format: what Hoova sends,
/// and what it reads back. No real key is ever used.
/// </summary>
[TestClass]
public sealed class RemoteEngineTests
{
    private const string Key = "test-key-not-real";

    private sealed class FakeServer(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Sent { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Sent = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) };
        }
    }

    private static readonly Capture Tribunal = new("tribunal", "Ce matin, l'avocat a plaidé devant le tribunal de Lyon.");

    private static async Task<(Explanation Final, FakeServer Server)> Explain(Provider provider, string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        var server = new FakeServer(status, body);
        var language = new ExplanationLanguage(new SimpleLanguageRecognizer(), systemLanguage: () => "fr");
        await using var engine = new RemoteEngine(provider, null, Key, language, new HttpClient(server));
        Explanation? last = null;
        await foreach (var explanation in engine.ExplainAsync(Tribunal)) last = explanation;
        return (last!, server);
    }

    [TestMethod]
    public async Task OpenAIStreamsChatCompletionsWithoutTemperature()
    {
        var (final, server) = await Explain(Provider.OpenAI,
            "data: {\"choices\":[{\"delta\":{\"role\":\"assistant\",\"content\":\"\"}}]}\n\n"
            + "data: {\"choices\":[{\"delta\":{\"content\":\"Le lieu \"}}]}\n\n"
            + "data: {\"choices\":[{\"delta\":{\"content\":\"de la justice.\"}}]}\n\n"
            + "data: [DONE]\n\n");
        Assert.AreEqual("Le lieu de la justice.", final.Text);
        Assert.IsTrue(final.IsFinal);
        Assert.AreEqual("https://api.openai.com/v1/chat/completions", server.Request!.RequestUri!.ToString());
        Assert.AreEqual("Bearer " + Key, server.Request.Headers.Authorization!.ToString());
        StringAssert.Contains(server.Sent, "\"model\":\"gpt-6-luna\"");
        StringAssert.Contains(server.Sent, "\"max_completion_tokens\":110");
        Assert.DoesNotContain("temperature", server.Sent!);
        StringAssert.Contains(server.Sent, "\"role\":\"system\"");
    }

    [TestMethod]
    public async Task AnthropicReadsTextDeltas()
    {
        var (final, server) = await Explain(Provider.Anthropic,
            "event: message_start\ndata: {\"type\":\"message_start\",\"message\":{}}\n\n"
            + "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"[?] Une salle \"}}\n\n"
            + "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"d'audience.\"}}\n\n"
            + "event: message_stop\ndata: {\"type\":\"message_stop\"}\n\n");
        Assert.AreEqual("Une salle d'audience.", final.Text);
        Assert.IsTrue(final.Uncertain);
        Assert.AreEqual("https://api.anthropic.com/v1/messages", server.Request!.RequestUri!.ToString());
        Assert.AreEqual(Key, server.Request.Headers.GetValues("x-api-key").Single());
        Assert.AreEqual("2023-06-01", server.Request.Headers.GetValues("anthropic-version").Single());
        StringAssert.Contains(server.Sent, "\"max_tokens\":110");
        StringAssert.Contains(server.Sent, "\"temperature\":0");
        StringAssert.Contains(server.Sent, "\"system\":\"You are Hoova.");
    }

    [TestMethod]
    public async Task GeminiSkipsThoughts()
    {
        var (final, server) = await Explain(Provider.Gemini,
            "data: {\"candidates\":[{\"content\":{\"role\":\"model\",\"parts\":[{\"text\":\"thinking\",\"thought\":true},{\"text\":\"Le tribunal \"}]}}]}\n\n"
            + "data: {\"candidates\":[{\"content\":{\"role\":\"model\",\"parts\":[{\"text\":\"juge.\"}]},\"finishReason\":\"STOP\"}]}\n\n");
        Assert.AreEqual("Le tribunal juge.", final.Text);
        Assert.AreEqual(
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:streamGenerateContent?alt=sse",
            server.Request!.RequestUri!.ToString());
        Assert.AreEqual(Key, server.Request.Headers.GetValues("x-goog-api-key").Single());
        StringAssert.Contains(server.Sent, "\"maxOutputTokens\":110");
        StringAssert.Contains(server.Sent, "\"includeThoughts\":false");
    }

    [TestMethod]
    public async Task MistralUsesTheOpenAIFormatWithMaxTokens()
    {
        var (final, server) = await Explain(Provider.Mistral,
            "data: {\"choices\":[{\"delta\":{\"content\":\"Juridiction.\"}}]}\n\ndata: [DONE]\n\n");
        Assert.AreEqual("Juridiction.", final.Text);
        Assert.AreEqual("https://api.mistral.ai/v1/chat/completions", server.Request!.RequestUri!.ToString());
        StringAssert.Contains(server.Sent, "\"max_tokens\":110");
        StringAssert.Contains(server.Sent, "\"temperature\":0");
    }

    [TestMethod]
    public async Task OllamaReadsJsonLinesWithoutKey()
    {
        var (final, server) = await Explain(Provider.Ollama,
            "{\"message\":{\"role\":\"assistant\",\"content\":\"Un lieu \"},\"done\":false}\n"
            + "{\"message\":{\"role\":\"assistant\",\"content\":\"de justice.\"},\"done\":false}\n"
            + "{\"message\":{\"role\":\"assistant\",\"content\":\"\"},\"done\":true}\n");
        Assert.AreEqual("Un lieu de justice.", final.Text);
        Assert.AreEqual("http://localhost:11434/api/chat", server.Request!.RequestUri!.ToString());
        Assert.IsNull(server.Request.Headers.Authorization);
        StringAssert.Contains(server.Sent, "\"num_predict\":110");
    }

    [TestMethod]
    [DataRow(401, EngineError.KeyRefused, "OpenAI refuse la clé API.")]
    [DataRow(402, EngineError.CreditExhausted, "Le crédit est épuisé chez OpenAI.")]
    [DataRow(404, EngineError.ModelNotFound, "Le modèle « gpt-6-luna » n'existe pas chez OpenAI.")]
    [DataRow(429, EngineError.RateLimited, "OpenAI refuse pour l'instant : trop de demandes, ou crédit épuisé.")]
    [DataRow(503, EngineError.ProviderUnavailable, "OpenAI ne répond pas pour l'instant.")]
    public async Task ErrorsBecomeClearSentences(int status, EngineError error, string message)
    {
        var failure = await Assert.ThrowsExactlyAsync<EngineException>(() => Explain(Provider.OpenAI, "{}", (HttpStatusCode)status));
        Assert.AreEqual(error, failure.Error);
        Assert.AreEqual(message, failure.Message);
        Assert.DoesNotContain(Key, failure.Message);
    }

    [TestMethod]
    public void ProvidersKeepTheMacsIdentifiers()
    {
        Assert.AreEqual(Provider.Gemini, Providers.FromId("gemini"));
        Assert.AreEqual("claude-haiku-5-5", Provider.Anthropic.DefaultModel());
        Assert.IsTrue(Provider.Ollama.IsLocal());
    }
}
