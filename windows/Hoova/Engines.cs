using Hoova.Core;
using Windows.Storage;

namespace Hoova;

/// <summary>The engines that write the explanations, with their files where the package keeps them.</summary>
internal static class Engines
{
    /// <summary>Where the models of Hoova go: the package's cache, never backed up, since a model downloads again.</summary>
    public static string ModelFolder => Path.Combine(ApplicationData.Current.LocalCacheFolder.Path, "models");

    /// <summary>
    /// The file of a model of Hoova, when it is complete on this PC; null otherwise. In the development builds only, the one
    /// downloaded for development too, outside the package, until the welcome window downloads it.
    /// </summary>
    public static string? ModelPath(LocalModel model)
    {
        if (ModelDownload.Ready(model, ModelFolder) is { } ready)
        {
            return ready;
        }

#if DEBUG
        string developer = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "HoovaDev", "models");
        return ModelDownload.Ready(model, developer);
#else
        return null;
#endif
    }

    /// <summary>
    /// A model of Hoova, run by the llama-server of the package, on the processor (the fastest on this PC, 25 November).
    /// </summary>
    /// <param name="log">Receives llama-server's log lines: times and sizes, never the text read.</param>
    public static IEngine CreateLocal(LocalModel model, ExplanationLanguage language, Action<string>? log = null)
    {
        string data = ApplicationData.Current.LocalCacheFolder.Path;
        var options = new LlamaServerOptions(
            Path.Combine(AppContext.BaseDirectory, "llama", "llama-server.exe"),
            ModelPath(model) ?? Path.Combine(ModelFolder, model.File))
        {
            ModelName = model.Name,
            GpuLayers = 0, // the processor: faster than this PC's graphics chip, and the package has no graphics backend
            CacheFolder = Path.Combine(data, "cache"), // the instructions, read once by the model, kept for the next load
            Log = log,
        };
#if DEBUG
        // The engine session's tests: a short wait before the model leaves memory, in seconds, in HoovaDev\idle-seconds.txt.
        string idle = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "HoovaDev", "idle-seconds.txt");
        if (File.Exists(idle) && int.TryParse(File.ReadAllText(idle).Trim(), out int seconds) && seconds > 0)
        {
            options = options with { IdleTimeout = TimeSpan.FromSeconds(seconds) };
        }
#endif
        return new LlamaServerEngine(options, language);
    }

    /// <summary>A provider's model, with the user's key (or none, for Ollama on this PC).</summary>
    public static IEngine CreateRemote(Provider provider, string? model, string key, ExplanationLanguage language) =>
        new RemoteEngine(provider, model, key, language);
}
