using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Hoova.Core;

namespace HoovaCore.Tests;

/// <summary>The download of a model, against a fake server that honours partial requests (Range) as Hugging Face does.</summary>
[TestClass]
public sealed class ModelDownloadTests
{
    private static readonly byte[] Content = Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7)).ToArray();

    private static LocalModel Model(string? sha = null) => LocalModel.E2B with
    {
        File = "test-model.gguf",
        Size = Content.Length,
        Sha256 = sha ?? Convert.ToHexStringLower(SHA256.HashData(Content)),
    };

    private sealed class FakeServer(bool honoursRange = true, int? cutAfter = null) : HttpMessageHandler
    {
        public List<long?> Starts { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var start = request.Headers.Range?.Ranges.First().From;
            Starts.Add(start);
            if (start >= Content.Length) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
            var from = honoursRange ? (int)(start ?? 0) : 0;
            var to = cutAfter is { } cut ? Math.Min(Content.Length, from + cut) : Content.Length;
            var response = new HttpResponseMessage(honoursRange && start is not null ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
            {
                Content = new StreamContent(new CuttingStream(Content[from..to], to < Content.Length)),
            };
            return Task.FromResult(response);
        }
    }

    /// <summary>A body that breaks off like a network cut once its bytes are read.</summary>
    private sealed class CuttingStream(byte[] bytes, bool cut) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            return read == 0 && cut ? throw new IOException("Connection reset.") : read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer, cancellationToken);
            return read == 0 && cut ? throw new IOException("Connection reset.") : read;
        }
    }

    private readonly List<string> folders = [];

    private string Folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hoova-download-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        folders.Add(folder);
        return folder;
    }

    /// <summary>The test's own temporary folders go away with it.</summary>
    [TestCleanup]
    public void RemoveFolders()
    {
        foreach (var folder in folders) Directory.Delete(folder, recursive: true);
    }

    [TestMethod]
    public async Task ACutDownloadResumesWhereItStopped()
    {
        var folder = Folder();
        var model = Model();
        var cut = new FakeServer(cutAfter: 100_000);
        var failure = await Assert.ThrowsExactlyAsync<EngineException>(() => ModelDownload.DownloadAsync(model, folder, new HttpClient(cut)));
        Assert.AreEqual(EngineError.DownloadFailed, failure.Error);
        Assert.AreEqual(100_000, ModelDownload.Downloaded(model, folder));

        var server = new FakeServer();
        var path = await ModelDownload.DownloadAsync(model, folder, new HttpClient(server));
        CollectionAssert.AreEqual(new long?[] { 100_000 }, server.Starts);
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(path));
        Assert.AreEqual(path, ModelDownload.Ready(model, folder));
        Assert.AreEqual(0, ModelDownload.SpaceNeeded(model, folder));
    }

    [TestMethod]
    public async Task AServerIgnoringTheResumptionStartsAgainFromZero()
    {
        var folder = Folder();
        var model = Model();
        await Assert.ThrowsExactlyAsync<EngineException>(() => ModelDownload.DownloadAsync(model, folder, new HttpClient(new FakeServer(cutAfter: 50_000))));
        var path = await ModelDownload.DownloadAsync(model, folder, new HttpClient(new FakeServer(honoursRange: false)));
        CollectionAssert.AreEqual(Content, File.ReadAllBytes(path));
    }

    [TestMethod]
    public async Task ADamagedFileIsDownloadedAgain()
    {
        var folder = Folder();
        var model = Model(sha: new string('0', 64));
        var failure = await Assert.ThrowsExactlyAsync<EngineException>(() => ModelDownload.DownloadAsync(model, folder, new HttpClient(new FakeServer())));
        Assert.AreEqual(EngineError.DownloadDamaged, failure.Error);
        Assert.AreEqual(0, ModelDownload.Downloaded(model, folder));
        Assert.IsNull(ModelDownload.Ready(model, folder));
    }

    [TestMethod]
    public async Task APathIsNeverAccepted()
    {
        var model = Model() with { File = @"..\elsewhere.gguf" };
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => ModelDownload.DownloadAsync(model, Folder(), new HttpClient(new FakeServer())));
    }

    [TestMethod]
    public void TheModelsArePinned()
    {
        Assert.AreEqual(LocalModel.E2B, LocalModel.Default);
        Assert.AreEqual(
            "https://huggingface.co/ggml-org/gemma-4-E2B-it-GGUF/resolve/2a8538c2e2d4687953a86c422c7c623cfd022880/gemma-4-E2B-it-Q4_0.gguf",
            LocalModel.E2B.Url.ToString());
    }
}
