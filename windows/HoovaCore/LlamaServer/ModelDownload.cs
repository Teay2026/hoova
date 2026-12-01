using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Hoova.Core;

/// <summary>
/// Downloads a model, resuming where it stopped (Download.swift). The bytes received are written as they come into
/// "file.partial", which survives a network cut as well as Hoova being stopped; the rest is asked for with a partial
/// request (Range). The file is renamed only once its size and its SHA-256 are right.
/// </summary>
public static class ModelDownload
{
    /// <summary>Room kept free on the disk beyond the model.</summary>
    private const long Margin = 500_000_000;

    /// <summary>The model's file, if it is in the folder and complete.</summary>
    public static string? Ready(LocalModel model, string folder)
    {
        var path = Path.Combine(folder, SafeName(model));
        return System.IO.File.Exists(path) && new FileInfo(path).Length == model.Size ? path : null;
    }

    /// <summary>What is already downloaded of a model not ready yet, in bytes: the download resumes from there.</summary>
    public static long Downloaded(LocalModel model, string folder)
    {
        var partial = Path.Combine(folder, SafeName(model) + ".partial");
        return System.IO.File.Exists(partial) ? new FileInfo(partial).Length : 0;
    }

    /// <summary>The room it still needs on the disk, in bytes; 0 once ready.</summary>
    public static long SpaceNeeded(LocalModel model, string folder) =>
        Ready(model, folder) is not null ? 0 : model.Size - Downloaded(model, folder) + Margin;

    /// <summary>Downloads the model into the folder and returns its path. <paramref name="progress"/> goes from 0 to 1.</summary>
    public static async Task<string> DownloadAsync(
        LocalModel model, string folder, HttpClient http, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var name = SafeName(model);
        if (Ready(model, folder) is { } ready) return ready;
        Directory.CreateDirectory(folder);
        var destination = Path.Combine(folder, name);
        var partial = destination + ".partial";
        if (FreeSpace(folder) is { } free && free < SpaceNeeded(model, folder))
            throw new EngineException(EngineError.DiskFull, "Le disque est plein. Libère de la place, puis réessaie : le téléchargement reprendra là où il en était.");

        await using (var file = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
        {
            var offset = file.Seek(0, SeekOrigin.End);
            if (offset < model.Size)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, model.Url);
                if (offset > 0) request.Headers.Range = new RangeHeaderValue(offset, null);
                HttpResponseMessage response;
                try
                {
                    response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                }
                catch (HttpRequestException e)
                {
                    throw Cut(e);
                }
                using (response)
                {
                    switch (response.StatusCode)
                    {
                        case HttpStatusCode.PartialContent:
                            break;
                        case HttpStatusCode.OK:
                            // The server sends the whole file, ignoring the resumption: start again from zero.
                            file.SetLength(0);
                            offset = 0;
                            break;
                        case HttpStatusCode.RequestedRangeNotSatisfiable:
                            // Nothing after what was already received.
                            break;
                        default:
                            throw new EngineException(EngineError.DownloadFailed,
                                $"Hugging Face ne donne pas le modèle pour l'instant (erreur {(int)response.StatusCode}). Réessaie plus tard.");
                    }
                    if (response.StatusCode != HttpStatusCode.RequestedRangeNotSatisfiable)
                        await CopyAsync(response, file, offset, model.Size, progress, cancellationToken);
                }
            }
        }

        // A file of another size or another content is damaged: it will start again from zero.
        if (new FileInfo(partial).Length != model.Size || !await HasHashAsync(partial, model.Sha256, cancellationToken))
        {
            System.IO.File.Delete(partial);
            throw new EngineException(EngineError.DownloadDamaged, "Le modèle est arrivé abîmé. Réessaie : il sera téléchargé de nouveau.");
        }
        System.IO.File.Move(partial, destination, overwrite: true);
        progress?.Report(1);
        return destination;
    }

    private static async Task CopyAsync(
        HttpResponseMessage response, FileStream file, long offset, long size, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var buffer = new byte[1 << 20];
        var written = offset;
        var reported = Stopwatch.StartNew();
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                written += read;
                if (reported.ElapsedMilliseconds < 100) continue;
                reported.Restart();
                progress?.Report(Math.Min((double)written / size, 0.999));
            }
        }
        catch (Exception e) when (e is IOException or HttpRequestException && !cancellationToken.IsCancellationRequested)
        {
            if (e is IOException io && io.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027))
                throw new EngineException(EngineError.DiskFull, "Le disque est plein. Libère de la place, puis réessaie : le téléchargement reprendra là où il en était.", e);
            throw Cut(e);
        }
    }

    private static async Task<bool> HasHashAsync(string path, string sha256, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        var hash = await SHA256.HashDataAsync(file, cancellationToken);
        return Convert.ToHexStringLower(hash) == sha256;
    }

    /// <summary>The file's name, refused when it is anything but a plain name: never ".." nor a folder.</summary>
    private static string SafeName(LocalModel model)
    {
        var name = model.File;
        if (name.Length == 0 || name.Contains("..", StringComparison.Ordinal) || Path.GetFileName(name) != name
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("The model's file must be a plain file name.", nameof(model));
        return name;
    }

    private static long? FreeSpace(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            return root is null ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static EngineException Cut(Exception e) =>
        new(EngineError.DownloadFailed, "Le téléchargement s'est arrêté : la connexion à Internet est coupée. Réessaie : il reprendra là où il en était.", e);
}
