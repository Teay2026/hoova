namespace Hoova.Core;

/// <summary>
/// A model Hoova runs on this PC, at a pinned revision of Hugging Face: Hoova always downloads the file it was tried with,
/// even if the repository changes later (LocalChoice.swift). The same facts are in shared/models.json.
/// </summary>
/// <param name="Id">"e2b" or "e4b", kept in the settings.</param>
/// <param name="Name">For the menu.</param>
/// <param name="Repository">The Hugging Face repository.</param>
/// <param name="Revision">The pinned commit of the repository.</param>
/// <param name="File">The GGUF file: a plain name, never a path.</param>
/// <param name="Size">Its size, in bytes.</param>
/// <param name="Sha256">Its SHA-256, checked after the download.</param>
/// <param name="Facts">
/// What to know to choose it. Speeds and memory measured on 25 November 2026 on a Ryzen 5 5600H with 16 GB, on the
/// processor, two explanations each (not a bench median); the accuracy is the Mac's bench.
/// </param>
public sealed record LocalModel(
    string Id, string Name, string Repository, string Revision, string File, long Size, string Sha256, ModelFacts Facts)
{
    /// <summary>Gemma 4 E2B: the fastest on a PC without a usable graphics chip. The model offered by default.</summary>
    public static LocalModel E2B { get; } = new(
        "e2b", "Gemma 4 E2B", "ggml-org/gemma-4-E2B-it-GGUF", "2a8538c2e2d4687953a86c422c7c623cfd022880",
        "gemma-4-E2B-it-Q4_0.gguf", 2_841_481_184, "8e30dff3ac4c8434c49a7036fa15564bdbb6044e42bf04550bf1a096ad7e6a52",
        new ModelFacts(
            Download: 2_841_481_184, Disk: 2_841_481_184, Memory: 3_550_000_000, FirstWord: TimeSpan.FromMilliseconds(600),
            Answer: TimeSpan.FromMilliseconds(2_200), LongPageFirstWord: null, RightSense: 0.76, IsLocal: true));

    /// <summary>Gemma 4 E4B: more accurate, about three times slower on the processor.</summary>
    public static LocalModel E4B { get; } = new(
        "e4b", "Gemma 4 E4B", "ggml-org/gemma-4-E4B-it-GGUF", "8903cb408c7df39cde2ed15fac397e6d7be92951",
        "gemma-4-E4B-it-Q4_0.gguf", 4_590_807_392, "a555b900214b477d8880e7832e0b8925e139b0159640036b09fe472b6f2097f2",
        new ModelFacts(
            Download: 4_590_807_392, Disk: 4_590_807_392, Memory: 5_650_000_000, FirstWord: TimeSpan.FromMilliseconds(1_650),
            Answer: TimeSpan.FromMilliseconds(5_900), LongPageFirstWord: null, RightSense: 0.87, IsLocal: true));

    public static IReadOnlyList<LocalModel> All { get; } = [E2B, E4B];

    public static LocalModel Default => E2B;

    public static LocalModel? FromId(string? id) => All.FirstOrDefault(model => model.Id == id);

    /// <summary>Where the file is downloaded from, at the pinned revision.</summary>
    public Uri Url => new($"https://huggingface.co/{Repository}/resolve/{Revision}/{File}");
}
