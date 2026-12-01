namespace Hoova.Core;

/// <summary>How to run llama-server. The paths come from the app: nothing is written in the code.</summary>
/// <param name="ServerPath">llama-server.exe.</param>
/// <param name="ModelPath">The model, a GGUF file.</param>
public sealed record LlamaServerOptions(string ServerPath, string ModelPath)
{
    /// <summary>The name of the model, for the menu.</summary>
    public string ModelName { get; init; } = "Gemma 4 E4B";

    /// <summary>The text around the passage sent to the model, in characters: 3,000, as on the Mac.</summary>
    public int ContextBudget { get; init; } = 3_000;

    /// <summary>
    /// The model's context, in tokens. Must hold the instructions, a prompt with 3,000 characters around it (up to about
    /// 3,000 tokens in Chinese or Japanese) and the answer.
    /// </summary>
    public int ContextSize { get; init; } = 8_192;

    /// <summary>The layers kept on the graphics chip; null leaves the choice to llama-server, 0 runs on the processor.</summary>
    public int? GpuLayers { get; init; }

    /// <summary>The processor threads; null leaves the choice to llama-server.</summary>
    public int? Threads { get; init; }

    /// <summary>The longest answer, in tokens, as on the Mac.</summary>
    public int MaxTokens { get; init; } = 110;

    /// <summary>Keep the answers to give them back at once; the bench turns it off to measure each case.</summary>
    public bool CachesAnswers { get; init; } = true;

    /// <summary>
    /// After this long without an explanation or a preparation, the model leaves memory, and comes back at the next
    /// gesture: 10 minutes, as on the Mac. Null keeps it loaded.
    /// </summary>
    public TimeSpan? IdleTimeout { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// A folder where llama-server keeps what the model drew from the instructions: a reload reads it back instead of
    /// reading the instructions again. Null keeps nothing on the disk.
    /// </summary>
    public string? CacheFolder { get; init; }

    /// <summary>How long loading the model may take before it is given up.</summary>
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Receives llama-server's log lines: times and sizes, never the text read.</summary>
    public Action<string>? Log { get; init; }
}
