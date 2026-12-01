namespace Hoova.Core;

/// <summary>An explanation, as it is being written, then complete.</summary>
/// <param name="Text">The whole text so far, without the mention of doubt nor stray formatting.</param>
/// <param name="Source">Where the explanation comes from, for the card.</param>
/// <param name="Uncertain">The model said it was not sure.</param>
/// <param name="IsFinal">The last one of the stream: the explanation is complete.</param>
public sealed record Explanation(string Text, ExplanationSource Source, bool Uncertain, bool IsFinal)
{
    /// <summary>What the model read and wrote, on the final explanation of an answer it just wrote.</summary>
    public GenerationStats? Stats { get; init; }

    /// <summary>The model had read this prompt beforehand (<see cref="IEngine.PrepareAsync(Capture, CancellationToken)"/>).</summary>
    public bool WasPrepared { get; init; }

    /// <summary>Given back from the memory of answers, without asking the model again.</summary>
    public bool FromMemory { get; init; }
}

/// <summary>Where an explanation comes from.</summary>
public enum ExplanationSource
{
    /// <summary>A definition found in the document itself (an acronym's long form).</summary>
    Document,

    /// <summary>A dictionary entry the model used (the Mac only, for now).</summary>
    Dictionary,

    /// <summary>The model alone.</summary>
    Model,
}

/// <summary>What the model read and wrote, and how long it took.</summary>
/// <param name="PromptTokens">The tokens of the whole prompt.</param>
/// <param name="CachedTokens">Those it did not have to read again, from its cache.</param>
/// <param name="ReadTokens">Those it read for this answer.</param>
/// <param name="GeneratedTokens">The tokens it wrote.</param>
public sealed record GenerationStats(
    int PromptTokens, int CachedTokens, int ReadTokens, int GeneratedTokens, TimeSpan ReadTime, TimeSpan WriteTime);
