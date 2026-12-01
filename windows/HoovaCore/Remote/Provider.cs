namespace Hoova.Core;

/// <summary>
/// The external providers (Engine.swift, Provider). Each has a default model: the fastest and cheapest it offers. The term,
/// the passage and the title go to the provider; Ollama runs on this PC, without a key.
/// </summary>
public enum Provider
{
    OpenAI,
    Anthropic,
    Gemini,
    Mistral,
    Ollama,
}

public static class Providers
{
    public static IReadOnlyList<Provider> All { get; } = Enum.GetValues<Provider>();

    /// <summary>The identifier kept in the settings and used by the bench: "openai", "anthropic"…</summary>
    public static string Id(this Provider provider) => provider switch
    {
        Provider.OpenAI => "openai",
        Provider.Anthropic => "anthropic",
        Provider.Gemini => "gemini",
        Provider.Mistral => "mistral",
        _ => "ollama",
    };

    public static Provider? FromId(string? id) => All.Cast<Provider?>().FirstOrDefault(p => p!.Value.Id() == id);

    public static string Name(this Provider provider) => provider switch
    {
        Provider.OpenAI => "OpenAI",
        Provider.Anthropic => "Anthropic",
        Provider.Gemini => "Google Gemini",
        Provider.Mistral => "Mistral",
        _ => "Ollama",
    };

    public static string DefaultModel(this Provider provider) => provider switch
    {
        Provider.OpenAI => "gpt-6-luna",
        Provider.Anthropic => "claude-haiku-5-5",
        Provider.Gemini => "gemini-3.5-flash-lite",
        Provider.Mistral => "mistral-small-latest",
        _ => "gemma4:e4b",
    };

    /// <summary>Ollama runs the model on this PC, without a key; the others receive the text read.</summary>
    public static bool IsLocal(this Provider provider) => provider == Provider.Ollama;

    /// <summary>The provider's address. A connection to it is opened ahead of time, except for Ollama, on this PC.</summary>
    public static Uri Address(this Provider provider) => new(provider switch
    {
        Provider.OpenAI => "https://api.openai.com/v1/",
        Provider.Anthropic => "https://api.anthropic.com/",
        Provider.Gemini => "https://generativelanguage.googleapis.com/",
        Provider.Mistral => "https://api.mistral.ai/v1/",
        _ => "http://localhost:11434/",
    });

    /// <summary>What to know to choose an external model (measured on the Mac with Gemini 3.5 Flash-Lite).</summary>
    public static ModelFacts Facts { get; } = new(
        Download: 0, Disk: 0, Memory: 30_000_000, FirstWord: TimeSpan.FromMilliseconds(550), Answer: TimeSpan.FromMilliseconds(665),
        LongPageFirstWord: null, RightSense: null, IsLocal: false);
}
