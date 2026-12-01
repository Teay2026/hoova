using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Hoova.Core;

/// <summary>
/// One run of llama-server: listening on 127.0.0.1 only, on a port and with a key drawn at random at each start, without its
/// web page and without network access of its own. The key goes through the environment, not the command line, which
/// Windows shows to anyone looking at the processes.
/// </summary>
internal sealed class LlamaServerProcess : IAsyncDisposable
{
    private const int KeptLogLines = 40;
    private readonly Process process;
    private readonly Queue<string> lastLines = new();

    public Uri Address { get; }
    public string Key { get; }
    public bool HasExited => process.HasExited;

    private LlamaServerProcess(Process process, Uri address, string key)
    {
        this.process = process;
        Address = address;
        Key = key;
    }

    public static async Task<LlamaServerProcess> StartAsync(
        LlamaServerOptions options, KillOnCloseJob? job, HttpClient http, CancellationToken cancellationToken)
    {
        if (!File.Exists(options.ServerPath)) throw new EngineException(EngineError.ServerMissing, "llama-server is missing.");
        if (!File.Exists(options.ModelPath)) throw new EngineException(EngineError.ModelMissing, "The model file is missing.");
        // A port found free can be taken in between: then the server stops at once, and another port is tried.
        for (var attempt = 1; ; attempt++)
        {
            var server = Launch(options, FreePort(), Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            if (OperatingSystem.IsWindows()) job?.Add(server.process.Handle);
            try
            {
                await server.WaitUntilReadyAsync(http, options.StartTimeout, cancellationToken);
                return server;
            }
            catch (EngineException) when (attempt < 3 && server.HasExited && server.BindFailed)
            {
                await server.DisposeAsync();
            }
            catch
            {
                await server.DisposeAsync();
                throw;
            }
        }
    }

    private static LlamaServerProcess Launch(LlamaServerOptions options, int port, string key)
    {
        var start = new ProcessStartInfo(options.ServerPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(options.ServerPath) ?? "",
        };
        start.Environment["LLAMA_API_KEY"] = key;
        foreach (var argument in (string[])["-m", options.ModelPath, "--host", "127.0.0.1", "--port", port.ToString(),
            "--no-ui", "--offline", "--parallel", "1", "--ctx-size", options.ContextSize.ToString()])
            start.ArgumentList.Add(argument);
        if (options.GpuLayers is { } layers) { start.ArgumentList.Add("--gpu-layers"); start.ArgumentList.Add(layers.ToString()); }
        if (options.Threads is { } threads) { start.ArgumentList.Add("--threads"); start.ArgumentList.Add(threads.ToString()); }
        if (options.CacheFolder is { } cache)
        {
            Directory.CreateDirectory(cache);
            start.ArgumentList.Add("--slot-save-path");
            start.ArgumentList.Add(cache);
        }

        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        var server = new LlamaServerProcess(process, new Uri($"http://127.0.0.1:{port}/"), key);
        void Received(object _, DataReceivedEventArgs e)
        {
            if (e.Data is null) return;
            lock (server.lastLines)
            {
                server.lastLines.Enqueue(e.Data);
                if (server.lastLines.Count > KeptLogLines) server.lastLines.Dequeue();
            }
            options.Log?.Invoke(e.Data);
        }
        process.OutputDataReceived += Received;
        process.ErrorDataReceived += Received;
        try
        {
            process.Start();
        }
        catch (Exception e)
        {
            throw new EngineException(EngineError.ServerFailed, "llama-server could not be started.", e);
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return server;
    }

    /// <summary>Waits until the model is loaded: /health answers 200, 503 while loading.</summary>
    private async Task WaitUntilReadyAsync(HttpClient http, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (process.HasExited)
                throw new EngineException(EngineError.ServerFailed, $"llama-server stopped while starting (code {process.ExitCode}). {LastLines()}");
            if (clock.Elapsed > timeout)
                throw new EngineException(EngineError.ServerFailed, $"llama-server did not load the model in {timeout.TotalSeconds:0} s.");
            try
            {
                using var response = await http.GetAsync(new Uri(Address, "health"), cancellationToken);
                if (response.StatusCode == HttpStatusCode.OK) return;
            }
            catch (HttpRequestException)
            {
                // Not listening yet.
            }
            await Task.Delay(100, cancellationToken);
        }
    }

    private bool BindFailed
    {
        get
        {
            lock (lastLines) return lastLines.Any(line => line.Contains("bind", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>The last lines of its log, for the error message: they hold times and sizes, never the text read.</summary>
    private string LastLines()
    {
        lock (lastLines) return string.Join(" | ", lastLines.TakeLast(5));
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            // Already gone, or it will be with Hoova's job.
        }
        process.Dispose();
    }
}
