using System.Text.Json;
using Hoova.Core;

namespace HoovaCore.Tests;

/// <summary>
/// The contract with the Mac: shared/prompts.json, written on a Mac from the Swift code itself
/// (shared/reference/generate.sh). Until it exists, these tests are inconclusive.
/// </summary>
[TestClass]
public sealed class ReferenceTests
{
    private static JsonDocument? References()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, "shared", "prompts.json");
            if (File.Exists(path)) return JsonDocument.Parse(File.ReadAllText(path));
            if (Directory.Exists(Path.Combine(folder.FullName, "shared"))) return null;
        }
        return null;
    }

    private static string? Get(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [TestMethod]
    public void PromptsAreTheMacsByteForByte()
    {
        using var references = References();
        if (references is null)
        {
            Assert.Inconclusive("shared/prompts.json is not written yet: run shared/reference/generate.sh on a Mac.");
            return;
        }
        var root = references.RootElement;
        Assert.AreEqual(Get(root, "instructions"), Prompts.Instructions, "instructions");
        foreach (var item in root.GetProperty("cases").EnumerateArray())
        {
            var capture = new Capture(Get(item, "term")!, Get(item, "context")!)
            {
                Title = Get(item, "title"), Beginning = Get(item, "beginning"), Before = Get(item, "before"), After = Get(item, "after"),
            };
            var grounding = new Grounding(Get(item, "fromDocument"), Get(item, "fromDictionary"));
            var prompt = Prompts.Prompt(
                capture, grounding, Get(item, "answerLanguage")!, item.GetProperty("budget").GetInt32(), Get(item, "passageLanguage"));
            Assert.AreEqual(Get(item, "prompt"), prompt, Get(item, "id"));
            if (item.TryGetProperty("gemma", out var gemma))
                Assert.AreEqual(Get(gemma, "text"), "<bos>" + GemmaFormat.Text(Prompts.Instructions, prompt), Get(item, "id"));
        }
        foreach (var split in root.GetProperty("splits").EnumerateArray())
        {
            var (text, uncertain) = Prompts.Split(Get(split, "raw")!);
            Assert.AreEqual(Get(split, "text"), text, Get(split, "raw"));
            Assert.AreEqual(split.GetProperty("uncertain").GetBoolean(), uncertain, Get(split, "raw"));
        }
    }
}
