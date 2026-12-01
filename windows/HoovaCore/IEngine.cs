namespace Hoova.Core;

/// <summary>What writes the explanations: the local model, or later an external one (Engine.swift).</summary>
public interface IEngine : IAsyncDisposable
{
    /// <summary>The name of the model, for the menu.</summary>
    string ModelName { get; }

    /// <summary>What is sent at most of the text around the passage, in characters.</summary>
    int ContextBudget { get; }

    /// <summary>Raised when the model enters memory (true) and when it leaves it (false).</summary>
    event Action<bool>? LoadedChanged;

    /// <summary>Loads the model and has it read the instructions; for an external model, opens the connection.</summary>
    Task PrepareAsync(CancellationToken cancellationToken = default);

    /// <summary>Has the model read this term's prompt ahead of the gesture: it will only have to write.</summary>
    Task PrepareAsync(Capture capture, CancellationToken cancellationToken = default);

    /// <summary>The explanation as it is being written: each item holds the whole text so far, the last one is final.</summary>
    IAsyncEnumerable<Explanation> ExplainAsync(Capture capture, CancellationToken cancellationToken = default);

    /// <summary>Frees the model's memory. It comes back at the next preparation or explanation.</summary>
    Task UnloadAsync();
}

/// <summary>Why an engine could not explain. The app turns it into a sentence for the card.</summary>
public enum EngineError
{
    /// <summary>No model chosen yet.</summary>
    NoModel,

    /// <summary>llama-server is not where it was said to be.</summary>
    ServerMissing,

    /// <summary>The model file is not where it was said to be.</summary>
    ModelMissing,

    /// <summary>llama-server did not start, or stopped while loading the model.</summary>
    ServerFailed,

    /// <summary>llama-server stopped, or refused, while answering.</summary>
    RequestFailed,

    /// <summary>No connection: the provider, or Ollama on this PC, cannot be reached.</summary>
    Offline,

    /// <summary>The provider refuses the API key.</summary>
    KeyRefused,

    /// <summary>The credit is used up at the provider.</summary>
    CreditExhausted,

    /// <summary>The model does not exist at the provider.</summary>
    ModelNotFound,

    /// <summary>Too many requests for now, or credit used up.</summary>
    RateLimited,

    /// <summary>The provider does not answer for now.</summary>
    ProviderUnavailable,

    /// <summary>Another error from the provider.</summary>
    ProviderError,

    /// <summary>Not enough room on the disk for the model.</summary>
    DiskFull,

    /// <summary>The download stopped or was refused; it resumes where it was.</summary>
    DownloadFailed,

    /// <summary>The model arrived damaged; it will be downloaded again.</summary>
    DownloadDamaged,
}

/// <summary>What to know about a model to choose it (Engine.swift, ModelFacts). Hoova says it, and recommends none.</summary>
/// <param name="Download">What is downloaded, in bytes; 0 for an external model.</param>
/// <param name="Disk">The room it takes once ready, in bytes.</param>
/// <param name="Memory">The memory it takes in use, in bytes; a local model gives it back after 10 minutes unused.</param>
/// <param name="FirstWord">The first word, on a short passage.</param>
/// <param name="Answer">The whole answer, on a short passage.</param>
/// <param name="LongPageFirstWord">The first word on a long page (3,000 characters around); null when not measured.</param>
/// <param name="RightSense">The share of ambiguous words it gets right (78 cases, on the Mac); null when not measured.</param>
/// <param name="IsLocal">Everything stays on this PC; otherwise the term, the passage and the title go to the provider.</param>
public sealed record ModelFacts(
    long Download, long Disk, long Memory, TimeSpan FirstWord, TimeSpan Answer, TimeSpan? LongPageFirstWord, double? RightSense, bool IsLocal);

/// <summary>An engine's failure. Its message is for the log: it never holds the text read.</summary>
public sealed class EngineException(EngineError error, string message, Exception? inner = null) : Exception(message, inner)
{
    public EngineError Error { get; } = error;
}

/// <summary>No model chosen: on the first launch, until the welcome window has one chosen.</summary>
public sealed class NoEngine : IEngine
{
    public string ModelName => "";
    public int ContextBudget => 0;

    public event Action<bool>? LoadedChanged { add { } remove { } }

    public Task PrepareAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task PrepareAsync(Capture capture, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UnloadAsync() => Task.CompletedTask;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public IAsyncEnumerable<Explanation> ExplainAsync(Capture capture, CancellationToken cancellationToken = default) =>
        throw new EngineException(EngineError.NoModel, "No model chosen yet.");
}
